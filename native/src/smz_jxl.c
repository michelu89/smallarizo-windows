#include "smz_native.h"

#include <stdlib.h>
#include <string.h>

#include <jxl/decode.h>

typedef struct {
    uint8_t *data;
    size_t capacity;
    int active;
} box_capture;

static void finish_box(JxlDecoder *decoder, box_capture *box, smz_decoded *image) {
    if (!box->active) return;
    size_t remaining = JxlDecoderReleaseBoxBuffer(decoder);
    size_t used = box->capacity - remaining;
    box->active = 0;
    if (used > 4 && !image->exif) {
        uint32_t offset = ((uint32_t)box->data[0] << 24) | ((uint32_t)box->data[1] << 16) | ((uint32_t)box->data[2] << 8) | box->data[3];
        if ((size_t)offset + 4 < used) {
            size_t length = used - 4 - offset;
            image->exif = (uint8_t *)malloc(length);
            if (image->exif) {
                memcpy(image->exif, box->data + 4 + offset, length);
                image->exif_length = length;
            }
        }
    }
    free(box->data);
    box->data = NULL;
    box->capacity = 0;
}

int smz_jxl_decode(const uint8_t *data, size_t length, int pixels_wanted, smz_decoded *image) {
    if (!data || !image) return -1;
    memset(image, 0, sizeof(*image));
    image->mirror = -1;
    JxlDecoder *decoder = JxlDecoderCreate(NULL);
    if (!decoder) return -2;
    int events = JXL_DEC_BASIC_INFO;
    if (pixels_wanted) events |= JXL_DEC_COLOR_ENCODING | JXL_DEC_FULL_IMAGE | JXL_DEC_BOX;
    int status = -3;
    box_capture box = {0};
    JxlPixelFormat format = {4, JXL_TYPE_UINT8, JXL_NATIVE_ENDIAN, 0};
    if (JxlDecoderSubscribeEvents(decoder, events) != JXL_DEC_SUCCESS) goto done;
    JxlDecoderSetDecompressBoxes(decoder, JXL_TRUE);
    if (JxlDecoderSetInput(decoder, data, length) != JXL_DEC_SUCCESS) goto done;
    JxlDecoderCloseInput(decoder);
    for (;;) {
        JxlDecoderStatus event = JxlDecoderProcessInput(decoder);
        if (event == JXL_DEC_ERROR || event == JXL_DEC_NEED_MORE_INPUT) goto done;
        if (event == JXL_DEC_SUCCESS) {
            finish_box(decoder, &box, image);
            status = pixels_wanted && !image->pixels ? -4 : 0;
            goto done;
        }
        if (event == JXL_DEC_BASIC_INFO) {
            JxlBasicInfo info;
            if (JxlDecoderGetBasicInfo(decoder, &info) != JXL_DEC_SUCCESS) goto done;
            int swap = info.orientation > 4;
            image->width = (int32_t)(swap ? info.ysize : info.xsize);
            image->height = (int32_t)(swap ? info.xsize : info.ysize);
            image->has_alpha = info.alpha_bits > 0;
            image->frames = info.have_animation ? 2 : 1;
            if (!pixels_wanted || info.have_animation) {
                status = 0;
                goto done;
            }
        } else if (event == JXL_DEC_COLOR_ENCODING) {
            size_t size = 0;
            if (JxlDecoderGetICCProfileSize(decoder, JXL_COLOR_PROFILE_TARGET_DATA, &size) == JXL_DEC_SUCCESS && size > 0) {
                image->icc = (uint8_t *)malloc(size);
                if (image->icc && JxlDecoderGetColorAsICCProfile(decoder, JXL_COLOR_PROFILE_TARGET_DATA, image->icc, size) == JXL_DEC_SUCCESS) {
                    image->icc_length = size;
                } else {
                    free(image->icc);
                    image->icc = NULL;
                }
            }
        } else if (event == JXL_DEC_NEED_IMAGE_OUT_BUFFER) {
            size_t size = 0;
            if (JxlDecoderImageOutBufferSize(decoder, &format, &size) != JXL_DEC_SUCCESS) goto done;
            free(image->pixels);
            image->pixels = (uint8_t *)malloc(size);
            if (!image->pixels || JxlDecoderSetImageOutBuffer(decoder, &format, image->pixels, size) != JXL_DEC_SUCCESS) goto done;
        } else if (event == JXL_DEC_BOX) {
            finish_box(decoder, &box, image);
            JxlBoxType type;
            if (JxlDecoderGetBoxType(decoder, type, JXL_TRUE) == JXL_DEC_SUCCESS && memcmp(type, "Exif", 4) == 0) {
                box.capacity = 65536;
                box.data = (uint8_t *)malloc(box.capacity);
                if (box.data && JxlDecoderSetBoxBuffer(decoder, box.data, box.capacity) == JXL_DEC_SUCCESS) box.active = 1;
            }
        } else if (event == JXL_DEC_BOX_NEED_MORE_OUTPUT) {
            if (!box.active) goto done;
            size_t remaining = JxlDecoderReleaseBoxBuffer(decoder);
            size_t used = box.capacity - remaining;
            size_t grown = box.capacity * 2;
            uint8_t *bigger = (uint8_t *)realloc(box.data, grown);
            if (!bigger) goto done;
            box.data = bigger;
            box.capacity = grown;
            if (JxlDecoderSetBoxBuffer(decoder, box.data + used, grown - used) != JXL_DEC_SUCCESS) goto done;
            box.capacity = grown;
            box.data = bigger;
        } else if (event == JXL_DEC_FULL_IMAGE) {
            continue;
        }
    }
done:
    if (box.data) free(box.data);
    JxlDecoderDestroy(decoder);
    if (status != 0) smz_decoded_release(image);
    return status;
}
