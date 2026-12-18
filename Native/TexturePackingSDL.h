#include "TexturePacking.h"

/* The FNA handle retains its original descriptor so a later write can
   promote the backing texture without changing the managed SurfaceFormat. */
static void RAL_ReplaceTextureBacking(SDLGPU_Renderer *renderer, SDLGPU_TextureHandle *handle, SDL_GPUTexture *texture)
{
    SDL_GPUTexture *old = handle->texture;
    handle->texture = texture;
    for (unsigned i = 0; i < SDL_arraysize(renderer->fragmentTextureSamplerBindings); i++) {
        if (renderer->fragmentTextureSamplerBindings[i].texture == old) {
            renderer->fragmentTextureSamplerBindings[i].texture = texture;
            renderer->needFragmentSamplerBind = 1;
        }
    }
    for (unsigned i = 0; i < SDL_arraysize(renderer->vertexTextureSamplerBindings); i++) {
        if (renderer->vertexTextureSamplerBindings[i].texture == old) {
            renderer->vertexTextureSamplerBindings[i].texture = texture;
            renderer->needVertexSamplerBind = 1;
        }
    }
    SDL_ReleaseGPUTexture(renderer->device, old);
}

static bool RAL_TryPackTexture(SDLGPU_Renderer *renderer, SDLGPU_TextureHandle *handle, const void *data)
{
    if (handle->createInfo.format != SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM ||
        handle->createInfo.type != SDL_GPU_TEXTURETYPE_2D ||
        handle->createInfo.usage != SDL_GPU_TEXTUREUSAGE_SAMPLER ||
        handle->createInfo.width > 4096 || handle->createInfo.height > 4096 ||
        (uint64_t)handle->createInfo.width * handle->createInfo.height < 16384 ||
        SDL_strcmp(SDL_GetGPUDeviceDriver(renderer->device), "metal") != 0)
        return false;

    const char *hint = SDL_GetHint("RAL_TEXTURE_PACKING");
    int mode = hint != NULL ? SDL_atoi(hint) : 0;
    SDL_GPUTextureFormat format;
    switch (mode) {
        case 1: format = SDL_GPU_TEXTUREFORMAT_B4G4R4A4_UNORM; break;
        case 4: format = SDL_GPU_TEXTUREFORMAT_ASTC_4x4_UNORM; break;
        case 6: format = SDL_GPU_TEXTUREFORMAT_ASTC_6x6_UNORM; break;
        case 8: format = SDL_GPU_TEXTUREFORMAT_ASTC_8x8_UNORM; break;
        default: return false;
    }

    SDL_GPUTextureCreateInfo info = handle->createInfo;
    info.format = format;
    if (!SDL_GPUTextureSupportsFormat(renderer->device, format, info.type, info.usage)) return false;
    uint32_t block = (uint32_t)mode;
    size_t size = RAL_PackedTextureSize(info.width, info.height, block);
    uint8_t *packed = SDL_malloc(size);
    if (packed == NULL) return false;
    if (!RAL_PackTexture(data, info.width, info.height, block, packed)) {
        SDL_free(packed);
        return false;
    }

    SDL_LockMutex(renderer->commandLock);
    SDL_GPUTexture *texture = SDL_CreateGPUTexture(renderer->device, &info);
    if (texture == NULL) {
        SDL_UnlockMutex(renderer->commandLock);
        SDL_free(packed);
        return false;
    }
    SDLGPU_INTERNAL_SetTextureData(renderer, texture, format, 0, 0, 0,
        info.width, info.height, 1, 0, 0, packed, (uint32_t)size, false);
    RAL_ReplaceTextureBacking(renderer, handle, texture);
    handle->ralPackedPixels = packed;
    handle->ralBlock = block;
    SDL_UnlockMutex(renderer->commandLock);
    return true;
}

static bool RAL_PromoteTexture(SDLGPU_Renderer *renderer, SDLGPU_TextureHandle *handle, bool replaceAll)
{
    if (handle->ralPackedPixels == NULL) return true;
    SDL_GPUTextureCreateInfo *info = &handle->createInfo;
    uint8_t *pixels = NULL;
    uint32_t bytes = info->width * info->height * 4;
    if (!replaceAll) {
        pixels = SDL_malloc(bytes);
        if (pixels == NULL) return false;
        RAL_UnpackTextureRegion(handle->ralPackedPixels, info->width, handle->ralBlock,
            0, 0, info->width, info->height, pixels);
    }

    SDL_LockMutex(renderer->commandLock);
    SDL_GPUTexture *texture = SDL_CreateGPUTexture(renderer->device, info);
    if (texture != NULL) {
        if (pixels != NULL)
            SDLGPU_INTERNAL_SetTextureData(renderer, texture, info->format, 0, 0, 0,
                info->width, info->height, 1, 0, 0, pixels, bytes, false);
        RAL_ReplaceTextureBacking(renderer, handle, texture);
        SDL_free(handle->ralPackedPixels);
        handle->ralPackedPixels = NULL;
    }
    SDL_UnlockMutex(renderer->commandLock);
    SDL_free(pixels);
    return texture != NULL;
}
