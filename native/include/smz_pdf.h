#ifndef SMZ_PDF_H
#define SMZ_PDF_H

#include <stddef.h>
#include <stdint.h>
#include "smz_native.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct smz_pdf smz_pdf;

typedef struct {
    int32_t width;
    int32_t height;
    int32_t bits_per_component;
    int32_t components;
    int32_t keep_untouched;
    int32_t is_jpeg;
    int32_t is_icc;
    int32_t has_smask;
    int32_t smask_width;
    int32_t smask_height;
    double effective_dpi;
    int64_t encoded_length;
} smz_pdf_image_info;

SMZ_API smz_pdf *smz_pdf_open(const char *path, const char *password, int *needs_password, char *error, size_t error_length);
SMZ_API void smz_pdf_close(smz_pdf *pdf);

SMZ_API int smz_pdf_is_encrypted(smz_pdf *pdf);
SMZ_API int smz_pdf_page_count(smz_pdf *pdf);
SMZ_API int smz_pdf_is_signed(smz_pdf *pdf);

typedef void (*smz_pdf_page_callback)(void *context, int page, int pages);
SMZ_API int smz_pdf_scan(smz_pdf *pdf, smz_pdf_page_callback callback, void *context);

SMZ_API int smz_pdf_image_info_at(smz_pdf *pdf, int index, smz_pdf_image_info *info);

SMZ_API int smz_pdf_image_pixels(smz_pdf *pdf, int index, uint8_t **data, size_t *length);
SMZ_API int smz_pdf_smask_pixels(smz_pdf *pdf, int index, uint8_t **data, size_t *length);

SMZ_API int smz_pdf_replace_with_jpeg(smz_pdf *pdf, int index, const uint8_t *jpeg, size_t length, int width, int height, int components);
SMZ_API int smz_pdf_replace_with_raw(smz_pdf *pdf, int index, const uint8_t *samples, size_t length, int width, int height);
SMZ_API int smz_pdf_replace_smask(smz_pdf *pdf, int index, const uint8_t *samples, size_t length, int width, int height);

SMZ_API int smz_pdf_merge_duplicate_images(smz_pdf *pdf);

SMZ_API int smz_pdf_write(smz_pdf *pdf, const char *path, char *error, size_t error_length);

SMZ_API void smz_pdf_free(void *pointer);

#ifdef __cplusplus
}
#endif

#endif
