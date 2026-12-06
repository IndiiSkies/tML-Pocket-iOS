#include "SDL_internal.h"
#include "events/SDL_keyboard_c.h"
#include "events/SDL_mouse_c.h"

static const SDL_MouseID kTmlVirtualMouse = 0x544D4C;

static SDL_Window *tml_find_window(void)
{
    SDL_Window *window = SDL_GetKeyboardFocus();
    if (!window) {
        window = SDL_GetMouseFocus();
    }
    if (!window) {
        int count = 0;
        SDL_Window **windows = SDL_GetWindows(&count);
        if (windows) {
            if (count > 0) {
                window = windows[0];
            }
            SDL_free(windows);
        }
    }
    return window;
}

SDL_DECLSPEC void TML_SDL_SendKey(int scancode, int down)
{
    if (scancode <= 0) {
        return;
    }
    SDL_SendKeyboardKey(0, SDL_GLOBAL_KEYBOARD_ID, 0, (SDL_Scancode)scancode, down != 0);
}

SDL_DECLSPEC void TML_SDL_SendMouseButton(int button, int down)
{
    SDL_Window *window = tml_find_window();
    if (!window || button <= 0) {
        return;
    }
    SDL_SendMouseButton(0, window, kTmlVirtualMouse, (Uint8)button, down != 0);
}

SDL_DECLSPEC void TML_SDL_SendMouseWheel(float y)
{
    SDL_Window *window = tml_find_window();
    if (!window || y == 0.0f) {
        return;
    }
    SDL_SendMouseWheel(0, window, kTmlVirtualMouse, 0.0f, y, SDL_MOUSEWHEEL_NORMAL);
}

SDL_DECLSPEC void TML_SDL_MovePointerNormalized(float normX, float normY)
{
    SDL_Window *window = tml_find_window();
    int w = 0;
    int h = 0;
    if (!window || !SDL_GetWindowSize(window, &w, &h) || w <= 0 || h <= 0) {
        return;
    }
    float x = SDL_clamp(normX * (float)w, 0.0f, (float)(w - 1));
    float y = SDL_clamp(normY * (float)h, 0.0f, (float)(h - 1));
    SDL_SendMouseMotion(0, window, kTmlVirtualMouse, false, x, y);
}
