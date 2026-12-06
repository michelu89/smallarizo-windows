#ifndef SMZ_NATIVE_H
#define SMZ_NATIVE_H

#include <stddef.h>
#include <stdint.h>

#if defined(SMZ_SHARED)
#define SMZ_API __declspec(dllexport)
#else
#define SMZ_API
#endif

#ifdef __cplusplus
extern "C" {
#endif

enum smz_pixel_layout { SMZ_RGBA = 0, SMZ_RGB = 1, SMZ_GRAY = 2 };

typedef struct {
    int32_t width;
    int32_t height;
    int32_t has_alpha;
    int32_t frames;
    int32_t rotation;
    int32_t mirror;
    uint8_t *pixels;
    uint8_t *icc;
    size_t icc_length;
    uint8_t *exif;
    size_t exif_length;
    uint8_t *xmp;
    size_t xmp_length;
} smz_decoded;

SMZ_API void smz_free(void *pointer);
SMZ_API void smz_decoded_release(smz_decoded *image);
SMZ_API const char *smz_versions(void);

SMZ_API int smz_jpeg_encode(const uint8_t *pixels, int width, int height, int stride, int layout, int quality, int subsampling,
                            int progressive, const uint8_t *icc, size_t icc_length, uint8_t **out, size_t *out_length);

SMZ_API int smz_webp_features(const uint8_t *data, size_t length, int *width, int *height, int *has_alpha, int *animated);
SMZ_API int smz_webp_decode(const uint8_t *data, size_t length, smz_decoded *image);
SMZ_API int smz_webp_encode(const uint8_t *rgba, int width, int height, int stride, float quality, int lossless, int method,
                            uint8_t **out, size_t *out_length);

SMZ_API int smz_avif_decode(const uint8_t *data, size_t length, int pixels_wanted, smz_decoded *image);
SMZ_API int smz_jxl_decode(const uint8_t *data, size_t length, int pixels_wanted, smz_decoded *image);

SMZ_API int32_t smz_oxipng(const uint8_t *input, size_t input_length, uint8_t level, uint8_t **out, size_t *out_length);
SMZ_API void smz_oxipng_release(uint8_t *pointer, size_t length);

typedef struct smz_pdf_merge smz_pdf_merge;

enum smz_merge_flags { SMZ_MERGE_ENCRYPTED = 1, SMZ_MERGE_SIGNED = 2, SMZ_MERGE_OUTLINE = 4 };

SMZ_API smz_pdf_merge *smz_pdf_merge_new(void);
SMZ_API int smz_pdf_merge_add_pdf(smz_pdf_merge *merge, const char *path, const char *password, int *needs_password, int *flags,
                                  char *error, size_t error_length);
SMZ_API int smz_pdf_merge_add_jpeg(smz_pdf_merge *merge, const uint8_t *jpeg, size_t length, int width, int height, int components);
SMZ_API int smz_pdf_merge_page_count(smz_pdf_merge *merge);
SMZ_API int smz_pdf_merge_write(smz_pdf_merge *merge, const char *path, char *error, size_t error_length);
SMZ_API void smz_pdf_merge_free(smz_pdf_merge *merge);

#ifdef __cplusplus
}
#endif

#endif
