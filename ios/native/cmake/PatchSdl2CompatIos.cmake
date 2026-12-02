# Patch upstream sdl2-compat for iOS:
# 1. Fix missing ", void *d))" on iPhoneSetAnimationCallback in src/sdl2_protos.h.
# 2. Provide base GL typedefs before SDL_opengl_glext.h on iOS (which has no desktop OpenGL/gl.h).

set(PROTO_FILE "src/sdl2_protos.h")
if(NOT EXISTS "${PROTO_FILE}")
    message(FATAL_ERROR "PatchSdl2CompatIos: src/sdl2_protos.h not found")
endif()

file(READ "${PROTO_FILE}" PROTO_CONTENT)
set(BROKEN "SDL2_PROTO(int,iPhoneSetAnimationCallback,(SDL_Window *a, int b, void (SDLCALL *c)(void *))")
set(FIXED "SDL2_PROTO(int,iPhoneSetAnimationCallback,(SDL_Window *a, int b, void (SDLCALL *c)(void *), void *d))")
string(FIND "${PROTO_CONTENT}" "${FIXED}" ALREADY_FIXED)
if(ALREADY_FIXED EQUAL -1)
    string(REPLACE "${BROKEN}" "${FIXED}" PROTO_CONTENT "${PROTO_CONTENT}")
    file(WRITE "${PROTO_FILE}" "${PROTO_CONTENT}")
    message(STATUS "Patched sdl2_protos.h iPhoneSetAnimationCallback signature for iOS")
endif()

set(COMPAT_FILE "src/sdl2_compat.c")
if(NOT EXISTS "${COMPAT_FILE}")
    message(FATAL_ERROR "PatchSdl2CompatIos: src/sdl2_compat.c not found")
endif()

file(READ "${COMPAT_FILE}" COMPAT_CONTENT)
string(FIND "${COMPAT_CONTENT}" "TML_IOS_GL_TYPEDEFS" GL_PATCHED)
if(GL_PATCHED EQUAL -1)
    set(GL_SHIM "/* TML_IOS_GL_TYPEDEFS */
#ifdef SDL_PLATFORM_IOS
typedef unsigned int GLenum;
typedef unsigned char GLboolean;
typedef unsigned int GLbitfield;
typedef void GLvoid;
typedef signed char GLbyte;
typedef short GLshort;
typedef int GLint;
typedef int GLsizei;
typedef unsigned char GLubyte;
typedef unsigned short GLushort;
typedef unsigned int GLuint;
typedef float GLfloat;
typedef float GLclampf;
typedef double GLdouble;
typedef double GLclampd;
#ifndef GLAPIENTRY
#define GLAPIENTRY
#endif
#ifndef GL_TEXTURE0
#define GL_TEXTURE0 0x84C0
#define GL_TEXTURE1 0x84C1
#define GL_TEXTURE2 0x84C2
#endif
#endif
#include <SDL3/SDL_opengl.h>")
    string(REPLACE "#include <SDL3/SDL_opengl.h>" "${GL_SHIM}" COMPAT_CONTENT "${COMPAT_CONTENT}")
    file(WRITE "${COMPAT_FILE}" "${COMPAT_CONTENT}")
    message(STATUS "Patched sdl2_compat.c with iOS base GL typedefs")
endif()

set(SYMS_FILE "src/sdl3_syms.h")
if(NOT EXISTS "${SYMS_FILE}")
    message(FATAL_ERROR "PatchSdl2CompatIos: src/sdl3_syms.h not found")
endif()

file(READ "${SYMS_FILE}" SYMS_CONTENT)
set(BROKEN_SYM "SDL3_SYM(void,iPhoneSetEventPump,SetiOSEventPump,(bool a),(a),)")
set(FIXED_SYM "SDL3_SYM(void,SetiOSEventPump,(bool a),(a),)")
string(FIND "${SYMS_CONTENT}" "${BROKEN_SYM}" HAS_BROKEN_SYM)
if(NOT HAS_BROKEN_SYM EQUAL -1)
    string(REPLACE "${BROKEN_SYM}" "${FIXED_SYM}" SYMS_CONTENT "${SYMS_CONTENT}")
    file(WRITE "${SYMS_FILE}" "${SYMS_CONTENT}")
    message(STATUS "Patched sdl3_syms.h SetiOSEventPump macro for iOS")
endif()

set(OBJC_FILE "src/sdl2_compat_objc.m")
if(EXISTS "${OBJC_FILE}")
    file(WRITE "${OBJC_FILE}" "/* iOS-compatible replacement for macOS Cocoa support in sdl2-compat */
#import <Foundation/Foundation.h>

__attribute__((visibility(\"hidden\"))) void SDL2Compat_NSLog(const char *prefix, const char *text)
{
    @autoreleasepool {
        NSString *nsText = text ? [NSString stringWithUTF8String:text] : @\"\";
        if (prefix && *prefix) {
            NSString *nsPrefix = [NSString stringWithUTF8String:prefix];
            NSLog(@\"%@%@\", nsPrefix, nsText);
        } else {
            NSLog(@\"%@\", nsText);
        }
    }
}

__attribute__((visibility(\"hidden\"))) void error_dialog(const char *errorMsg)
{
    NSLog(@\"[sdl2-compat fatal] %s\", errorMsg ? errorMsg : \"\");
}
")
    message(STATUS "Replaced sdl2_compat_objc.m with UIKit/Foundation iOS implementation")
endif()

set(CMAKE_FILE "CMakeLists.txt")
if(EXISTS "${CMAKE_FILE}")
    file(READ "${CMAKE_FILE}" CMAKE_CONTENT)
    string(REPLACE "-Wl,-framework,AppKit" "-Wl,-framework,Foundation" CMAKE_CONTENT "${CMAKE_CONTENT}")
    string(REPLACE "-Wl,-framework,Cocoa" "-Wl,-framework,Foundation" CMAKE_CONTENT "${CMAKE_CONTENT}")
    file(WRITE "${CMAKE_FILE}" "${CMAKE_CONTENT}")
    message(STATUS "Replaced macOS AppKit/Cocoa linker flags with Foundation for iOS")
endif()
