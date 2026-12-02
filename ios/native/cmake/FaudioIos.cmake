# Build FAudio for iOS targeting SDL3 CoreAudio (no macOS 10.9 target override).
set(FAUDIO_DIR "${LIBS_DIR}/FAudio")

add_library(FAudio-shared SHARED
    "${FAUDIO_DIR}/src/F3DAudio.c"
    "${FAUDIO_DIR}/src/FACT.c"
    "${FAUDIO_DIR}/src/FACT3D.c"
    "${FAUDIO_DIR}/src/FACT_internal.c"
    "${FAUDIO_DIR}/src/FAPOBase.c"
    "${FAUDIO_DIR}/src/FAPOFX.c"
    "${FAUDIO_DIR}/src/FAPOFX_echo.c"
    "${FAUDIO_DIR}/src/FAPOFX_eq.c"
    "${FAUDIO_DIR}/src/FAPOFX_masteringlimiter.c"
    "${FAUDIO_DIR}/src/FAPOFX_reverb.c"
    "${FAUDIO_DIR}/src/FAudio.c"
    "${FAUDIO_DIR}/src/FAudioFX_collector.c"
    "${FAUDIO_DIR}/src/FAudioFX_reverb.c"
    "${FAUDIO_DIR}/src/FAudioFX_volumemeter.c"
    "${FAUDIO_DIR}/src/FAudio_internal.c"
    "${FAUDIO_DIR}/src/FAudio_internal_simd.c"
    "${FAUDIO_DIR}/src/FAudio_operationset.c"
    "${FAUDIO_DIR}/src/FAudio_platform_sdl3.c"
    "${FAUDIO_DIR}/src/XNA_Song.c"
)

target_include_directories(FAudio-shared PUBLIC
    "${FAUDIO_DIR}/include"
    "${FAUDIO_DIR}/src"
    "${SDL3_INCLUDE_DIRS}"
)

target_compile_definitions(FAudio-shared PRIVATE
    FAUDIO_SDL3_PLATFORM=1
    $<$<CONFIG:Release>:FAUDIO_DISABLE_DEBUGCONFIGURATION=1>
)

target_compile_options(FAudio-shared PRIVATE -std=c99)
target_link_libraries(FAudio-shared PRIVATE SDL3-shared m)
# FAudio uses #pragma pack(1) structs containing pointers (F3DAUDIO_DISTANCE_CURVE),
# which Apple ld_prime rejects under chained fixups unless -no_fixup_chains is passed.
target_link_options(FAudio-shared PRIVATE "-Wl,-no_fixup_chains")

set_target_properties(FAudio-shared PROPERTIES
    OUTPUT_NAME "FAudio"
    INSTALL_NAME_DIR "@rpath"
    MACOSX_RPATH ON
)
