# Patch pinned RotatingArtDev/SDL3 for iOS:
# 1. Opt-in A15+ (MTLGPUFamilyApple8) lossy Metal texture compression for sampled RGBA8 textures >= 16384 px.
# 2. Keep UIKit software keyboard textField focusable (1x1 alpha=0.02 instead of hidden=YES).

set(METAL_FILE "src/gpu/metal/SDL_gpu_metal.m")
if(NOT EXISTS "${METAL_FILE}")
    message(FATAL_ERROR "PatchSdl3Ios: ${METAL_FILE} not found")
endif()

file(READ "${METAL_FILE}" METAL_CONTENT)
string(FIND "${METAL_CONTENT}" "TML_IOS_COMPRESS_TEXTURES" METAL_PATCHED)
if(METAL_PATCHED EQUAL -1)
    set(TEXTURE_ANCHOR "    texture = [renderer->device newTextureWithDescriptor:textureDescriptor];")
    string(FIND "${METAL_CONTENT}" "${TEXTURE_ANCHOR}" TEXTURE_POS)
    if(TEXTURE_POS EQUAL -1)
        message(FATAL_ERROR "PatchSdl3Ios: Metal texture creation anchor not found in ${METAL_FILE}")
    endif()
    set(TEXTURE_PATCH [=[#if TARGET_OS_IOS && !TARGET_OS_SIMULATOR
    if (SDL_GetHintBoolean("TML_IOS_COMPRESS_TEXTURES", false) &&
        createinfo->type == SDL_GPU_TEXTURETYPE_2D &&
        createinfo->usage == SDL_GPU_TEXTUREUSAGE_SAMPLER &&
        textureDescriptor.pixelFormat == MTLPixelFormatRGBA8Unorm &&
        (Uint64)createinfo->width * createinfo->height >= 16384 &&
        [renderer->device supportsFamily:MTLGPUFamilyApple8]) {
        textureDescriptor.compressionType = MTLTextureCompressionTypeLossy;
    }
#endif
    texture = [renderer->device newTextureWithDescriptor:textureDescriptor];
#if TARGET_OS_IOS && !TARGET_OS_SIMULATOR
    if (!texture && textureDescriptor.compressionType == MTLTextureCompressionTypeLossy) {
        textureDescriptor.compressionType = MTLTextureCompressionTypeLossless;
        texture = [renderer->device newTextureWithDescriptor:textureDescriptor];
    }
#endif]=])
    string(REPLACE "${TEXTURE_ANCHOR}" "${TEXTURE_PATCH}" METAL_CONTENT "${METAL_CONTENT}")
    file(WRITE "${METAL_FILE}" "${METAL_CONTENT}")
    message(STATUS "Patched SDL_gpu_metal.m with A15+ lossy Metal texture compression")
endif()

set(UIKIT_FILE "src/video/uikit/SDL_uikitviewcontroller.m")
if(NOT EXISTS "${UIKIT_FILE}")
    message(FATAL_ERROR "PatchSdl3Ios: ${UIKIT_FILE} not found")
endif()

file(READ "${UIKIT_FILE}" UIKIT_CONTENT)
string(FIND "${UIKIT_CONTENT}" "TML_IOS_KEYBOARD_RESPONDER" UIKIT_PATCHED)
if(UIKIT_PATCHED EQUAL -1)
    set(KEYBOARD_ANCHOR "    textField.hidden = YES;")
    string(FIND "${UIKIT_CONTENT}" "${KEYBOARD_ANCHOR}" KEYBOARD_POS)
    if(KEYBOARD_POS EQUAL -1)
        message(FATAL_ERROR "PatchSdl3Ios: UIKit keyboard textField anchor not found in ${UIKIT_FILE}")
    endif()
    set(KEYBOARD_PATCH [=[    /* TML_IOS_KEYBOARD_RESPONDER */
    textField.frame = CGRectMake(0, 0, 1, 1);
    textField.alpha = 0.02;
    textField.accessibilityElementsHidden = YES;]=])
    string(REPLACE "${KEYBOARD_ANCHOR}" "${KEYBOARD_PATCH}" UIKIT_CONTENT "${UIKIT_CONTENT}")
    file(WRITE "${UIKIT_FILE}" "${UIKIT_CONTENT}")
    message(STATUS "Patched SDL_uikitviewcontroller.m keyboard responder for iOS")
endif()
