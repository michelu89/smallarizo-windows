#include "smz_native.h"

#include <setjmp.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <jpeglib.h>
#include <webp/decode.h>
#include <webp/encode.h>

int32_t smz_oxipng_optimize(const uint8_t *input, size_t input_length, uint8_t level, uint8_t **out, size_t *out_length);
void smz_oxipng_free(uint8_t *pointer, size_t length);

void smz_free(void *pointer) { free(pointer); }

void smz_decoded_release(smz_decoded *image) {
    if (!image) return;
    free(image->pixels);
    free(image->icc);
    free(image->exif);
    free(image->xmp);
    memset(image, 0, sizeof(*image));
}

const char *smz_versions(void) {
    static char text[160];
    if (!text[0]) {
        int webp = WebPGetEncoderVersion();
        snprintf(text, sizeof(text), "libwebp %d.%d.%d", (webp >> 16) & 0xff, (webp >> 8) & 0xff, webp & 0xff);
    }
    return text;
}

static uint8_t *copy_bytes(const uint8_t *data, size_t length) {
    if (!data || length == 0) return NULL;
    uint8_t *copy = (uint8_t *)malloc(length);
    if (copy) memcpy(copy, data, length);
    return copy;
}

typedef struct {
    struct jpeg_error_mgr base;
    jmp_buf escape;
} smz_jpeg_error;

static void smz_jpeg_fail(j_common_ptr info) {
    smz_jpeg_error *error = (smz_jpeg_error *)info->err;
    longjmp(error->escape, 1);
}

static void smz_jpeg_silent(j_common_ptr info, int level) {
    (void)info;
    (void)level;
}

int smz_jpeg_encode(const uint8_t *pixels, int width, int height, int stride, int layout, int quality, int subsampling,
                    int progressive, const uint8_t *icc, size_t icc_length, uint8_t **out, size_t *out_length) {
    if (!pixels || !out || !out_length || width <= 0 || height <= 0) return -1;
    *out = NULL;
    *out_length = 0;
    struct jpeg_compress_struct info;
    smz_jpeg_error error;
    unsigned char *volatile buffer = NULL;
    unsigned long size = 0;
    info.err = jpeg_std_error(&error.base);
    error.base.error_exit = smz_jpeg_fail;
    error.base.emit_message = smz_jpeg_silent;
    if (setjmp(error.escape)) {
        jpeg_destroy_compress(&info);
        free(buffer);
        return -3;
    }
    jpeg_create_compress(&info);
    jpeg_mem_dest(&info, (unsigned char **)&buffer, &size);
    info.image_width = (JDIMENSION)width;
    info.image_height = (JDIMENSION)height;
    if (layout == SMZ_GRAY) {
        info.input_components = 1;
        info.in_color_space = JCS_GRAYSCALE;
    } else if (layout == SMZ_RGB) {
        info.input_components = 3;
        info.in_color_space = JCS_RGB;
    } else {
        info.input_components = 4;
        info.in_color_space = JCS_EXT_RGBA;
    }
    jpeg_set_defaults(&info);
    jpeg_set_quality(&info, quality < 1 ? 1 : quality > 100 ? 100 : quality, TRUE);
    if (layout != SMZ_GRAY) {
        int h = subsampling == 0 ? 1 : 2;
        int v = subsampling == 2 ? 2 : 1;
        info.comp_info[0].h_samp_factor = h;
        info.comp_info[0].v_samp_factor = v;
        info.comp_info[1].h_samp_factor = 1;
        info.comp_info[1].v_samp_factor = 1;
        info.comp_info[2].h_samp_factor = 1;
        info.comp_info[2].v_samp_factor = 1;
    }
    info.optimize_coding = TRUE;
    info.dct_method = JDCT_ISLOW;
    if (progressive) jpeg_simple_progression(&info);
    jpeg_start_compress(&info, TRUE);
    if (icc && icc_length > 0) jpeg_write_icc_profile(&info, icc, (unsigned int)icc_length);
    while (info.next_scanline < info.image_height) {
        JSAMPROW row = (JSAMPROW)(pixels + (size_t)info.next_scanline * (size_t)stride);
        jpeg_write_scanlines(&info, &row, 1);
    }
    jpeg_finish_compress(&info);
    jpeg_destroy_compress(&info);
    if (!buffer || size == 0) {
        free(buffer);
        return -3;
    }
    *out = (uint8_t *)malloc(size);
    if (*out) {
        memcpy(*out, buffer, size);
        *out_length = size;
    }
    free(buffer);
    return *out ? 0 : -2;
}

int smz_webp_features(const uint8_t *data, size_t length, int *width, int *height, int *has_alpha, int *animated) {
    WebPBitstreamFeatures features;
    if (!data || WebPGetFeatures(data, length, &features) != VP8_STATUS_OK) return -1;
    if (width) *width = features.width;
    if (height) *height = features.height;
    if (has_alpha) *has_alpha = features.has_alpha;
    if (animated) *animated = features.has_animation;
    return 0;
}

int smz_webp_decode(const uint8_t *data, size_t length, smz_decoded *image) {
    if (!data || !image) return -1;
    memset(image, 0, sizeof(*image));
    WebPBitstreamFeatures features;
    if (WebPGetFeatures(data, length, &features) != VP8_STATUS_OK) return -1;
    image->width = features.width;
    image->height = features.height;
    image->has_alpha = features.has_alpha;
    image->frames = features.has_animation ? 2 : 1;
    if (features.has_animation) return 0;
    size_t bytes = (size_t)features.width * (size_t)features.height * 4;
    image->pixels = (uint8_t *)malloc(bytes);
    if (!image->pixels) return -2;
    if (!WebPDecodeRGBAInto(data, length, image->pixels, bytes, features.width * 4)) {
        smz_decoded_release(image);
        return -3;
    }
    return 0;
}

int smz_webp_encode(const uint8_t *rgba, int width, int height, int stride, float quality, int lossless, int method,
                    uint8_t **out, size_t *out_length) {
    if (!rgba || !out || !out_length || width <= 0 || height <= 0) return -1;
    *out = NULL;
    *out_length = 0;
    WebPConfig config;
    if (!WebPConfigPreset(&config, WEBP_PRESET_DEFAULT, quality)) return -2;
    config.lossless = lossless ? 1 : 0;
    config.method = method < 0 ? 0 : method > 6 ? 6 : method;
    config.alpha_quality = 100;
    config.use_sharp_yuv = lossless ? 0 : 1;
    if (lossless) WebPConfigLosslessPreset(&config, config.method > 6 ? 6 : config.method);
    if (!WebPValidateConfig(&config)) return -2;
    WebPPicture picture;
    if (!WebPPictureInit(&picture)) return -2;
    picture.use_argb = lossless ? 1 : 0;
    picture.width = width;
    picture.height = height;
    if (!WebPPictureImportRGBA(&picture, rgba, stride)) {
        WebPPictureFree(&picture);
        return -3;
    }
    WebPMemoryWriter writer;
    WebPMemoryWriterInit(&writer);
    picture.writer = WebPMemoryWrite;
    picture.custom_ptr = &writer;
    int ok = WebPEncode(&config, &picture);
    WebPPictureFree(&picture);
    if (ok && writer.size > 0) {
        *out = copy_bytes(writer.mem, writer.size);
        *out_length = *out ? writer.size : 0;
    }
    WebPMemoryWriterClear(&writer);
    return ok && *out ? 0 : -4;
}

int32_t smz_oxipng(const uint8_t *input, size_t input_length, uint8_t level, uint8_t **out, size_t *out_length) {
    return smz_oxipng_optimize(input, input_length, level, out, out_length);
}

void smz_oxipng_release(uint8_t *pointer, size_t length) { smz_oxipng_free(pointer, length); }
