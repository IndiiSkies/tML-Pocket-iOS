#ifndef RAL_TEXTURE_PACKING_H
#define RAL_TEXTURE_PACKING_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#if defined(__aarch64__) && !defined(RAL_TEXTURE_SCALAR)
#include <arm_neon.h>
#endif

/* block=1 is Metal ABGR4 (RGBA4444 texels); other blocks are ASTC LDR. */
static size_t RAL_PackedTextureSize(uint32_t width, uint32_t height, uint32_t block)
{
    if (block == 1) return (size_t)width * height * 2;
    return ((width + block - 1) / block) * (size_t)((height + block - 1) / block) * 16;
}

static bool RAL_TextureRowMatches(const uint8_t *pixels, uint32_t count, uint32_t color)
{
#if defined(__aarch64__) && !defined(RAL_TEXTURE_SCALAR)
    const uint32x4_t expected = vdupq_n_u32(color);
    while (count >= 4) {
        const uint32x4_t actual = vreinterpretq_u32_u8(vld1q_u8(pixels));
        if (vminvq_u32(vceqq_u32(actual, expected)) == 0) return false;
        pixels += 16;
        count -= 4;
    }
#endif
    while (count-- != 0) {
        uint32_t pixel;
        memcpy(&pixel, pixels, sizeof pixel);
        if (pixel != color) return false;
        pixels += 4;
    }
    return true;
}

static bool RAL_PackTexture(const uint8_t *rgba, uint32_t width, uint32_t height,
                            uint32_t block, uint8_t *packed)
{
    if (block == 1) {
        size_t i = 0;
        const size_t length = (size_t)width * height;
#if defined(__aarch64__) && !defined(RAL_TEXTURE_SCALAR)
        const uint8x16_t high = vdupq_n_u8(240);
        for (; length - i >= 16; i += 16) {
            const uint8x16x4_t rgba16 = vld4q_u8(rgba + i * 4);
            uint8x16_t valid = vdupq_n_u8(255);
            for (unsigned c = 0; c < 4; c++) {
                uint8x16_t channel = rgba16.val[c];
                uint8x16_t exact = vorrq_u8(vandq_u8(channel, high), vshrq_n_u8(channel, 4));
                valid = vandq_u8(valid, vceqq_u8(channel, exact));
            }
            if (vminvq_u8(valid) == 0) return false;

            uint8x16x2_t out;
            out.val[0] = vorrq_u8(vandq_u8(rgba16.val[2], high), vshrq_n_u8(rgba16.val[3], 4));
            out.val[1] = vorrq_u8(vandq_u8(rgba16.val[0], high), vshrq_n_u8(rgba16.val[1], 4));
            vst2q_u8(packed + i * 2, out);
        }
#endif
        for (; i < length; i++) {
            const uint8_t *pixel = rgba + i * 4;
            for (unsigned c = 0; c < 4; c++)
                if ((pixel[c] >> 4) != (pixel[c] & 15)) return false;
            packed[i * 2] = (pixel[2] & 240) | (pixel[3] >> 4);
            packed[i * 2 + 1] = (pixel[0] & 240) | (pixel[1] >> 4);
        }
        return true;
    }

    /* ASTC LDR constant-color (void-extent) blocks. Use the original
       format if any block needs more than one color. */
    const uint8_t extent[] = {0xfc, 0xfd, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff};
    for (uint32_t y = 0; y < height; y += block) {
        for (uint32_t x = 0; x < width; x += block, packed += 16) {
            const uint8_t *color = rgba + ((size_t)y * width + x) * 4;
            uint32_t word;
            memcpy(&word, color, sizeof word);
            const uint32_t count = width - x < block ? width - x : block;
            for (uint32_t row = y; row < height && row < y + block; row++)
                if (!RAL_TextureRowMatches(rgba + ((size_t)row * width + x) * 4, count, word)) return false;
            memcpy(packed, extent, sizeof extent);
            for (unsigned c = 0; c < 4; c++) {
                packed[8 + c * 2] = color[c];
                packed[9 + c * 2] = color[c];
            }
        }
    }
    return true;
}

static void RAL_UnpackTextureRegion(const uint8_t *packed, uint32_t width, uint32_t block,
                                    uint32_t x, uint32_t y, uint32_t w, uint32_t h, uint8_t *rgba)
{
    const size_t blocksPerRow = (width + block - 1) / block;
    for (uint32_t row = y; row < y + h; row++) {
        for (uint32_t col = x; col < x + w; col++, rgba += 4) {
            if (block == 1) {
                const uint8_t *pixel = packed + ((size_t)row * width + col) * 2;
                rgba[0] = (pixel[1] >> 4) * 17;
                rgba[1] = (pixel[1] & 15) * 17;
                rgba[2] = (pixel[0] >> 4) * 17;
                rgba[3] = (pixel[0] & 15) * 17;
            } else {
                const uint8_t *color = packed + ((row / block) * blocksPerRow + col / block) * 16 + 8;
                for (unsigned c = 0; c < 4; c++) rgba[c] = color[c * 2];
            }
        }
    }
}

#endif
