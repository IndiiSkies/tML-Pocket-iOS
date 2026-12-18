"""Apply the opt-in packed texture path to the pinned SDL FNA3D driver."""
from pathlib import Path
import sys

native = Path(__file__).resolve().parent
driver = Path(sys.argv[1]) / "src"
path = driver / "FNA3D_Driver_SDL.c"
text = path.read_text()


def replace(anchor, replacement):
    global text
    if text.count(anchor) != 1:
        raise RuntimeError(f"FNA3D texture packing anchor changed: {anchor[:90]}")
    text = text.replace(anchor, replacement)


if '#include "TexturePackingSDL.h"' not in text:
    replace("uint8_t boundAsRenderTarget;\n} SDLGPU_TextureHandle;",
            """uint8_t boundAsRenderTarget;
    bool ralUploaded;
    uint8_t *ralPackedPixels;
    uint32_t ralBlock;
} SDLGPU_TextureHandle;""")
    replace("textureHandle->boundAsRenderTarget = 0;",
            """textureHandle->boundAsRenderTarget = 0;
    textureHandle->ralUploaded = false;
    textureHandle->ralPackedPixels = NULL;
    textureHandle->ralBlock = 0;""")
    replace("\tSDL_free(handle);\n}\n\nstatic void SDLGPU_INTERNAL_DestroyFauxBackbuffer",
            "\tSDL_free(handle->ralPackedPixels);\n\tSDL_free(handle);\n}\n\nstatic void SDLGPU_INTERNAL_DestroyFauxBackbuffer")
    replace("static void SDLGPU_SetTextureData2D(", '#include "TexturePackingSDL.h"\n\nstatic void SDLGPU_SetTextureData2D(')
    replace("""(textureHandle->createInfo.num_levels <= 1);

\tSDLGPU_INTERNAL_SetTextureData(""", """(textureHandle->createInfo.num_levels <= 1);

    SDLGPU_Renderer *renderer = (SDLGPU_Renderer*) driverData;
    const bool replaceAll = cycleTexture && w > 0 && h > 0 &&
        (uint64_t)w * h * 4 == (uint64_t)dataLength;
    if (!textureHandle->ralUploaded && replaceAll && RAL_TryPackTexture(renderer, textureHandle, data)) {
        textureHandle->ralUploaded = true;
        return;
    }
    textureHandle->ralUploaded = true;
    if (!RAL_PromoteTexture(renderer, textureHandle, replaceAll)) {
        FNA3D_LogError("Failed to restore full-precision texture backing");
        return;
    }
\tSDLGPU_INTERNAL_SetTextureData(""")
    anchor = "static void SDLGPU_GetTextureData2D("
    start = text.index(anchor)
    end = text.index("static void SDLGPU_GetTextureData3D(", start)
    body = text[start:end]
    hook = "\tSDLGPU_INTERNAL_GetTextureData("
    if body.count(hook) != 1:
        raise RuntimeError("FNA3D 2D readback anchor changed")
    text = text[:start] + body.replace(hook, """    if (textureHandle->ralPackedPixels != NULL) {
        if (level == 0 && data != NULL && x >= 0 && y >= 0 && w > 0 && h > 0 &&
            (uint64_t)x + w <= textureHandle->createInfo.width &&
            (uint64_t)y + h <= textureHandle->createInfo.height &&
            dataLength >= 0 && (uint64_t)w * h * 4 <= (uint64_t)dataLength) {
            RAL_UnpackTextureRegion(textureHandle->ralPackedPixels, textureHandle->createInfo.width,
                textureHandle->ralBlock, x, y, w, h, data);
        } else {
            FNA3D_LogError("Invalid packed texture readback region");
        }
        return;
    }

""" + hook) + text[end:]
    path.write_text(text)

for name in ("TexturePacking.h", "TexturePackingSDL.h"):
    (driver / name).write_bytes((native / name).read_bytes())
