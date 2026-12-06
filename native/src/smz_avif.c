#include "smz_native.h"

#include <stdlib.h>
#include <string.h>

#include <avif/avif.h>

static uint8_t *copy_rw(const avifRWData *data, size_t *length) {
    *length = 0;
    if (!data || !data->data || data->size == 0) return NULL;
    uint8_t *copy = (uint8_t *)malloc(data->size);
    if (!copy) return NULL;
    memcpy(copy, data->data, data->size);
    *length = data->size;
    return copy;
}

int smz_avif_decode(const uint8_t *data, size_t length, int pixels_wanted, smz_decoded *image) {
    if (!data || !image) return -1;
    memset(image, 0, sizeof(*image));
    image->rotation = 0;
    image->mirror = -1;
    avifDecoder *decoder = avifDecoderCreate();
    if (!decoder) return -2;
    decoder->strictFlags = AVIF_STRICT_DISABLED;
    decoder->ignoreXMP = AVIF_FALSE;
    decoder->ignoreExif = AVIF_FALSE;
    int status = -3;
    if (avifDecoderSetIOMemory(decoder, data, length) != AVIF_RESULT_OK || avifDecoderParse(decoder) != AVIF_RESULT_OK) goto done;
    image->frames = decoder->imageCount;
    image->has_alpha = decoder->alphaPresent ? 1 : 0;
    image->width = (int32_t)decoder->image->width;
    image->height = (int32_t)decoder->image->height;
    if (!pixels_wanted || decoder->imageCount > 1) {
        status = 0;
        goto done;
    }
    if (avifDecoderNextImage(decoder) != AVIF_RESULT_OK) goto done;
    avifImage *decoded = decoder->image;
    image->width = (int32_t)decoded->width;
    image->height = (int32_t)decoded->height;
    image->has_alpha = decoded->alphaPlane != NULL;
    if (decoded->transformFlags & AVIF_TRANSFORM_IROT) image->rotation = decoded->irot.angle;
    if (decoded->transformFlags & AVIF_TRANSFORM_IMIR) image->mirror = decoded->imir.axis;
    image->icc = copy_rw(&decoded->icc, &image->icc_length);
    image->exif = copy_rw(&decoded->exif, &image->exif_length);
    image->xmp = copy_rw(&decoded->xmp, &image->xmp_length);

    avifRGBImage rgb;
    avifRGBImageSetDefaults(&rgb, decoded);
    rgb.format = AVIF_RGB_FORMAT_RGBA;
    rgb.depth = 8;
    rgb.rowBytes = decoded->width * 4;
    rgb.pixels = (uint8_t *)malloc((size_t)rgb.rowBytes * decoded->height);
    if (!rgb.pixels) goto done;
    if (avifImageYUVToRGB(decoded, &rgb) != AVIF_RESULT_OK) {
        free(rgb.pixels);
        goto done;
    }
    image->pixels = rgb.pixels;
    status = 0;
done:
    avifDecoderDestroy(decoder);
    if (status != 0) smz_decoded_release(image);
    return status;
}
