#include <limits.h>
#include <stddef.h>
#include <stdint.h>
#include "webp/decode.h"

#if defined(_WIN32)
#define FS_API __declspec(dllexport)
#else
#define FS_API __attribute__((visibility("default")))
#endif

FS_API int frameshelf_webp_info(const uint8_t* bytes, size_t length, int* width, int* height) {
    WebPBitstreamFeatures input;
    if (!bytes || !width || !height ||
        WebPGetFeatures(bytes, length, &input) != VP8_STATUS_OK || input.has_animation) return 0;
    *width = input.width;
    *height = input.height;
    return 1;
}

FS_API int frameshelf_webp_decode(const uint8_t* bytes, size_t length,
        int width, int height, uint8_t* pixels, size_t capacity) {
    WebPDecoderConfig cfg;
    int stride;
    VP8StatusCode result;
    if (!bytes || !pixels || width < 1 || height < 1 || width > INT_MAX / 4) return 0;
    stride = width * 4;
    if (capacity / (size_t)stride < (size_t)height || !WebPInitDecoderConfig(&cfg)) return 0;
    if (WebPGetFeatures(bytes, length, &cfg.input) != VP8_STATUS_OK ||
        cfg.input.has_animation || width > cfg.input.width || height > cfg.input.height) return 0;
    cfg.output.colorspace = MODE_BGRA;
    cfg.output.is_external_memory = 1;
    cfg.output.u.RGBA.rgba = pixels;
    cfg.output.u.RGBA.stride = stride;
    cfg.output.u.RGBA.size = capacity;
    cfg.options.use_scaling = width != cfg.input.width || height != cfg.input.height;
    cfg.options.scaled_width = width;
    cfg.options.scaled_height = height;
    result = WebPDecode(bytes, length, &cfg);
    WebPFreeDecBuffer(&cfg.output);
    return result == VP8_STATUS_OK;
}
