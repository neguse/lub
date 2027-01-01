cmake_minimum_required(VERSION 3.22)
project(lub C CXX)
if(APPLE)
  enable_language(OBJC)
endif()

# lub and the third-party libraries must agree on whether assert is compiled in, so there is always a build type.
get_property(LUB_MULTI_CONFIG GLOBAL PROPERTY GENERATOR_IS_MULTI_CONFIG)
if(NOT CMAKE_BUILD_TYPE AND NOT LUB_MULTI_CONFIG)
  set(CMAKE_BUILD_TYPE Release CACHE STRING "Release, RelWithDebInfo or Debug" FORCE)
endif()

set(CMAKE_C_STANDARD 17)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# Sources are UTF-8 (Japanese comments); without /utf-8 MSVC decodes them with
# the system code page (CP932 on jp Windows) and can mis-parse multibyte
# sequences as line continuations. Applies to every target incl. smoke tests.
if(MSVC)
  add_compile_options(/utf-8)
endif()

# Every machine gives the same bits: a * b + c is rounded twice, also where the
# processor has an instruction that rounds once. MSVC does so by itself.
if(NOT MSVC)
  add_compile_options(-ffp-contract=off)
endif()

# Emscripten branch toggle. LUB_WASM is the canonical flag for everything
# downstream — the rest of this file checks it instead of EMSCRIPTEN directly
# so it's easy to grep all of the wasm-specific divergences.
if(EMSCRIPTEN)
  set(LUB_WASM ON)
endif()

# Compiled dependencies are pinned as git submodules under third_party/ so
# their sources live at stable in-tree paths. Run
#   git submodule update --init
# after cloning. Pinned versions: SDL 00268e7 (36 commits after release-3.4.22
# on release-3.4.x), Box2D 4f5245d (8 commits after v3.2.0), Box3D c49bcc6 (54
# commits after v0.1.0).
if(NOT EXISTS ${CMAKE_CURRENT_SOURCE_DIR}/third_party/SDL/CMakeLists.txt)
  message(FATAL_ERROR "Submodules are missing. Run: git submodule update --init")
endif()

# The runtime also becomes a shared library (lub_shared), so everything statically linked is built as PIC (tess2 / lub itself).
# Third-party libraries are built with the same setting by third_party/CMakeLists.txt.
if(NOT LUB_WASM)
  set(CMAKE_POSITION_INDEPENDENT_CODE ON)
endif()

# Linux uses Vulkan as its default native backend, so its loader and headers
# remain required. Windows defaults to D3D12 and adds the Vulkan backend only
# when the SDK is available.
# Third-party libraries (the OpenXR loader) are also built with the same Vulkan, so it is searched for before cmake/LubDeps.cmake.
set(LUB_HAS_VULKAN OFF)
if(NOT LUB_WASM)
  if(CMAKE_SYSTEM_NAME STREQUAL "Linux" OR ANDROID)
    # On Android the Vulkan headers and libvulkan.so are in the NDK sysroot.
    find_package(Vulkan REQUIRED)
    set(LUB_HAS_VULKAN ON)
  elseif(WIN32)
    find_package(Vulkan QUIET)
    if(Vulkan_FOUND)
      set(LUB_HAS_VULKAN ON)
    else()
      message(STATUS "Vulkan SDK not found; Windows Vulkan backend is disabled")
    endif()
  endif()
endif()

# Third-party libraries (SDL3, Box2D, Box3D, OpenXR loader) are built into <build>/deps/ by third_party/CMakeLists.txt and used from there.
include(cmake/LubDeps.cmake)
find_package(SDL3 REQUIRED CONFIG PATHS "${LUB_DEPS_PREFIX}" NO_DEFAULT_PATH NO_CMAKE_FIND_ROOT_PATH)
find_package(box2d REQUIRED CONFIG PATHS "${LUB_DEPS_PREFIX}" NO_DEFAULT_PATH NO_CMAKE_FIND_ROOT_PATH)
find_package(box3d REQUIRED CONFIG PATHS "${LUB_DEPS_PREFIX}" NO_DEFAULT_PATH NO_CMAKE_FIND_ROOT_PATH)

# The C that the tcs VM links (src/tcs-runtime/CMakeLists.txt)
add_subdirectory(src/tcs-runtime)

# libtess2 (glyph outline tessellation for font_glyph_mesh)
add_library(tess2 STATIC
  third_party/libtess2/Source/bucketalloc.c
  third_party/libtess2/Source/dict.c
  third_party/libtess2/Source/geom.c
  third_party/libtess2/Source/mesh.c
  third_party/libtess2/Source/priorityq.c
  third_party/libtess2/Source/sweep.c
  third_party/libtess2/Source/tess.c
)
target_include_directories(tess2 PUBLIC third_party/libtess2/Include)

# --- Slang prebuilt -------------------------------------------------------
# We use the Slang prebuilt release (slang.h + slang.lib/libslang.so + DLLs).
# The header tree lives under third_party/slang/include (in-tree). The binary
# pieces (lib/, on Windows also bin/) are gitignored. Auto-fetch them from
# GitHub releases when missing or of another version than the headers, so a
# checkout of any age builds out of the box.
#
# emscripten: skip the native prebuilt. shader.cpp delegates Slang
# compilation to the browser-side slang-wasm bridge via EM_JS.
#
# LUB_NO_SLANG builds a player without the compiler. It can only use shaders
# from the shader cache (src/shader_cache.h), which a player with Slang
# fills. iOS and Android have no Slang prebuilt, so they are always built
# this way.
set(SLANG_VERSION "2026.24.2")
# The prebuilt lib/ (and bin/ on Windows) is fetched for the target architecture.
# A cross build points this at its own tree so it does not mix with the host's libraries.
set(SLANG_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/third_party/slang" CACHE PATH "Slang prebuilt lib/ and bin/")
option(LUB_NO_SLANG "Build a player without the Slang shader compiler" OFF)
if(CMAKE_SYSTEM_NAME STREQUAL "iOS" OR ANDROID)
  set(LUB_NO_SLANG ON CACHE BOOL "" FORCE)
endif()
set(LUB_HAS_SLANG OFF)
if(NOT LUB_WASM AND NOT LUB_NO_SLANG)
  set(LUB_HAS_SLANG ON)
endif()
# The Windows prebuilts (Slang, DXC, Agility SDK, WARP) are split per CPU. DXC and the NuGet packages are placed in bin/<LUB_WIN_ARCH>.
if(WIN32)
  if(CMAKE_SYSTEM_PROCESSOR MATCHES "^(ARM64|arm64|aarch64)$")
    set(LUB_WIN_ARCH arm64)
    set(_slang_win_arch aarch64)
  else()
    set(LUB_WIN_ARCH x64)
    set(_slang_win_arch x86_64)
  endif()
endif()
if(LUB_HAS_SLANG)
  if(WIN32)
    set(_slang_lib_marker "${SLANG_ROOT}/lib/slang.lib")
    set(_slang_archive_url
      "https://github.com/shader-slang/slang/releases/download/v${SLANG_VERSION}/slang-${SLANG_VERSION}-windows-${_slang_win_arch}.zip")
  elseif(APPLE)
    set(_slang_lib_marker "${SLANG_ROOT}/lib/libslang.dylib")
    set(_slang_archive_url
      "https://github.com/shader-slang/slang/releases/download/v${SLANG_VERSION}/slang-${SLANG_VERSION}-macos-aarch64.tar.gz")
  elseif(CMAKE_SYSTEM_NAME STREQUAL "Linux" AND CMAKE_SYSTEM_PROCESSOR MATCHES "^(aarch64|arm64)$")
    set(_slang_lib_marker "${SLANG_ROOT}/lib/libslang.so")
    set(_slang_archive_url
      "https://github.com/shader-slang/slang/releases/download/v${SLANG_VERSION}/slang-${SLANG_VERSION}-linux-aarch64.tar.gz")
  else()
    set(_slang_lib_marker "${SLANG_ROOT}/lib/libslang.so")
    set(_slang_archive_url
      "https://github.com/shader-slang/slang/releases/download/v${SLANG_VERSION}/slang-${SLANG_VERSION}-linux-x86_64.tar.gz")
  endif()
  # Names the archive that lib/ and bin/ came from, next to the libraries so that a copy or a cache of lib/ keeps it.
  set(_slang_stamp "${SLANG_ROOT}/lib/slang-prebuilt.txt")
  set(_slang_installed "")
  if(EXISTS "${_slang_stamp}")
    file(READ "${_slang_stamp}" _slang_installed)
  endif()
  if(NOT EXISTS "${_slang_lib_marker}" OR NOT _slang_installed STREQUAL _slang_archive_url)
    message(STATUS "Slang prebuilt of ${_slang_archive_url} is not in ${SLANG_ROOT}; downloading")
    set(_slang_archive "${CMAKE_CURRENT_BINARY_DIR}/_slang_prebuilt.archive")
    set(_slang_extract "${CMAKE_CURRENT_BINARY_DIR}/_slang_prebuilt")
    file(DOWNLOAD "${_slang_archive_url}" "${_slang_archive}" SHOW_PROGRESS STATUS _slang_dl_status)
    list(GET _slang_dl_status 0 _slang_dl_code)
    if(NOT _slang_dl_code EQUAL 0)
      message(FATAL_ERROR "Failed to download Slang prebuilt: ${_slang_dl_status}")
    endif()
    file(REMOVE_RECURSE "${_slang_extract}")
    file(ARCHIVE_EXTRACT INPUT "${_slang_archive}" DESTINATION "${_slang_extract}")
    file(REMOVE "${_slang_stamp}")
    set(_slang_dirs lib)
    if(WIN32)
      list(APPEND _slang_dirs bin)
    endif()
    foreach(_slang_dir ${_slang_dirs})
      file(GLOB _slang_items RELATIVE "${_slang_extract}/${_slang_dir}" "${_slang_extract}/${_slang_dir}/*")
      foreach(_slang_item ${_slang_items})
        # A name with the version in it does not replace the one of another version, and scripts/package-release.sh takes all that it finds.
        string(REPLACE "${SLANG_VERSION}" "*" _slang_any_version "${_slang_item}")
        if(NOT _slang_any_version STREQUAL _slang_item)
          file(GLOB _slang_others "${SLANG_ROOT}/${_slang_dir}/${_slang_any_version}")
          if(_slang_others)
            file(REMOVE_RECURSE ${_slang_others})
          endif()
        endif()
        file(COPY "${_slang_extract}/${_slang_dir}/${_slang_item}" DESTINATION "${SLANG_ROOT}/${_slang_dir}")
      endforeach()
    endforeach()
    if(NOT EXISTS "${_slang_lib_marker}")
      message(FATAL_ERROR "Slang archive did not contain ${_slang_lib_marker}")
    endif()
    file(WRITE "${_slang_stamp}" "${_slang_archive_url}")
  endif()

  # --- DXC (dxcompiler.dll) -------------------------------------------------
  # The d3d12 backend compiles Slang -> DXIL, and Slang delegates DXIL emission
  # to dxcompiler.dll, which the Slang prebuilt does not bundle. src/dxc.cpp has
  # it compile the HLSL that tcs writes, with the header of the same release.
  # Fetch it from the DirectXShaderCompiler release into ${SLANG_ROOT}/bin, which
  # is already copied next to lub.exe post-build. DXC >= 1.8.2502 signs DXIL with
  # the open-source validator hash, so dxil.dll is not needed.
  # License: University of Illinois/NCSA (LLVM Release License).
  if(WIN32)
    set(_dxc_marker "${SLANG_ROOT}/bin/dxcompiler.dll")
    # DXC license bundled for distribution (copied next to lub.exe as dxc-LICENSE-*.txt)
    set(_dxc_license_marker "${SLANG_ROOT}/bin/dxc-LICENSE-MS.txt")
    # In lib/, whose files are not copied next to lub.exe
    set(LUB_DXC_INCLUDE "${SLANG_ROOT}/lib/dxc")
    set(_dxc_archive_url
      "https://github.com/microsoft/DirectXShaderCompiler/releases/download/v1.9.2602.24/dxc_2026_05_27.zip")
    if(NOT EXISTS "${_dxc_marker}" OR NOT EXISTS "${_dxc_license_marker}" OR NOT EXISTS "${LUB_DXC_INCLUDE}/dxcapi.h")
      message(STATUS "dxcompiler.dll, its license or its header missing; downloading ${_dxc_archive_url}")
      set(_dxc_archive "${CMAKE_CURRENT_BINARY_DIR}/_dxc_prebuilt.archive")
      set(_dxc_extract "${CMAKE_CURRENT_BINARY_DIR}/_dxc_prebuilt")
      file(DOWNLOAD "${_dxc_archive_url}" "${_dxc_archive}" SHOW_PROGRESS STATUS _dxc_dl_status)
      list(GET _dxc_dl_status 0 _dxc_dl_code)
      if(NOT _dxc_dl_code EQUAL 0)
        message(FATAL_ERROR "Failed to download DXC prebuilt: ${_dxc_dl_status}")
      endif()
      file(REMOVE_RECURSE "${_dxc_extract}")
      file(ARCHIVE_EXTRACT INPUT "${_dxc_archive}" DESTINATION "${_dxc_extract}")
      file(COPY "${_dxc_extract}/bin/${LUB_WIN_ARCH}/dxcompiler.dll" DESTINATION "${SLANG_ROOT}/bin")
      file(COPY "${_dxc_extract}/inc/dxcapi.h" DESTINATION "${LUB_DXC_INCLUDE}")
      foreach(_dxc_license LLVM MIT MS)
        file(COPY_FILE "${_dxc_extract}/LICENSE-${_dxc_license}.txt" "${SLANG_ROOT}/bin/dxc-LICENSE-${_dxc_license}.txt")
      endforeach()
      if(NOT EXISTS "${_dxc_marker}")
        message(FATAL_ERROR "DXC archive did not contain bin/${LUB_WIN_ARCH}/dxcompiler.dll")
      endif()
    endif()
  endif()

  # --- DirectX 12 Agility SDK -----------------------------------------------
  # The d3d12 backend runs on the Agility SDK runtime instead of the inbox
  # D3D12: D3D12Core.dll ships next to lub.exe under D3D12/ and the exe
  # exports D3D12SDKVersion / D3D12SDKPath (backend_d3d12.cpp). Headers come
  # from the same NuGet package so D3D12_SDK_VERSION matches the DLL. The
  # package is redistributable (its LICENSE.txt covers build/native/bin).
  if(WIN32)
    set(LUB_AGILITY_VERSION "1.619.5")
    set(LUB_AGILITY_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/third_party/d3d12agility")
    set(_agility_marker "${LUB_AGILITY_ROOT}/build/native/bin/${LUB_WIN_ARCH}/D3D12Core.dll")
    if(NOT EXISTS "${_agility_marker}")
      set(_agility_url
        "https://www.nuget.org/api/v2/package/Microsoft.Direct3D.D3D12/${LUB_AGILITY_VERSION}")
      message(STATUS "Agility SDK missing; downloading ${_agility_url}")
      set(_agility_archive "${CMAKE_CURRENT_BINARY_DIR}/_agility_sdk.zip")
      file(DOWNLOAD "${_agility_url}" "${_agility_archive}" SHOW_PROGRESS STATUS _agility_dl_status)
      list(GET _agility_dl_status 0 _agility_dl_code)
      if(NOT _agility_dl_code EQUAL 0)
        message(FATAL_ERROR "Failed to download the Agility SDK: ${_agility_dl_status}")
      endif()
      file(REMOVE_RECURSE "${LUB_AGILITY_ROOT}")
      file(ARCHIVE_EXTRACT INPUT "${_agility_archive}" DESTINATION "${LUB_AGILITY_ROOT}")
      if(NOT EXISTS "${_agility_marker}")
        message(FATAL_ERROR "Agility SDK package did not contain build/native/bin/${LUB_WIN_ARCH}/D3D12Core.dll")
      endif()
    endif()
    # WARP from its own NuGet package for software-rasterizer runs (CI golden):
    # the runtime uses a d3d10warp.dll placed next to the exe.
    option(LUB_FETCH_WARP "Stage the NuGet WARP (d3d10warp.dll) next to lub.exe" OFF)
    if(LUB_FETCH_WARP)
      set(LUB_WARP_VERSION "1.0.20")
      set(LUB_WARP_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/third_party/d3d12warp")
      set(_warp_marker "${LUB_WARP_ROOT}/build/native/bin/${LUB_WIN_ARCH}/d3d10warp.dll")
      if(NOT EXISTS "${_warp_marker}")
        set(_warp_url
          "https://www.nuget.org/api/v2/package/Microsoft.Direct3D.WARP/${LUB_WARP_VERSION}")
        message(STATUS "WARP missing; downloading ${_warp_url}")
        set(_warp_archive "${CMAKE_CURRENT_BINARY_DIR}/_warp.zip")
        file(DOWNLOAD "${_warp_url}" "${_warp_archive}" SHOW_PROGRESS STATUS _warp_dl_status)
        list(GET _warp_dl_status 0 _warp_dl_code)
        if(NOT _warp_dl_code EQUAL 0)
          message(FATAL_ERROR "Failed to download WARP: ${_warp_dl_status}")
        endif()
        file(REMOVE_RECURSE "${LUB_WARP_ROOT}")
        file(ARCHIVE_EXTRACT INPUT "${_warp_archive}" DESTINATION "${LUB_WARP_ROOT}")
        if(NOT EXISTS "${_warp_marker}")
          message(FATAL_ERROR "WARP package did not contain build/native/bin/${LUB_WIN_ARCH}/d3d10warp.dll")
        endif()
      endif()
    endif()
  endif()
endif()

# Source list. capture.c itself is backend-agnostic (uses g_backend->capture)
# and compiles everywhere. backend_sdlgpu.c / backend_d3d12.cpp are
# native-only; wasm builds ship the webgpu backend alone.
set(LUB_SOURCES
  src/app.c
  src/backend_choice.c
  src/api_xr.c
  src/host_api.c
  src/input.c
  src/api_core.c
  src/api_gfx.c
  src/api_sys.c
  src/api_audio.c
  src/api_app.c
  src/api_io.c
  src/api_font.c
  src/api_mesh.c
  src/lubx/vorbis.c
  src/pass.c
  src/pick.c
  src/profile.c
  src/gpu_stats.c
  src/pixel_format.c
  src/gpu_time.c
  src/resources.c
  src/versions.c
  src/pages.c
  src/content_hash.c
  src/physics_box2d.c
  src/physics_box3d.c
  src/shader.cpp
  src/spirv_layout.c
  src/pipeline.c
  src/capture.c
  src/digest.c
  src/stb_impl.c
  src/audio.c
  src/miniaudio_impl.c
  src/gltf.c
  src/host.c
  src/surfacenets.c
  src/sdf.c
  src/font.c
  src/ui.cpp
  third_party/imgui/imgui.cpp
  third_party/imgui/imgui_draw.cpp
  third_party/imgui/imgui_tables.cpp
  third_party/imgui/imgui_widgets.cpp
)
list(APPEND LUB_SOURCES src/backend_webgpu.c)
# Generated shader cache (required data for players without slang)
list(APPEND LUB_SOURCES src/shader_cache.c)
list(APPEND LUB_SOURCES src/log.c src/path_util.c src/csproj.c)
# Every path a game gives goes through the file layer (src/files.h). Its cs-lib/ and tcs-system/ are packs of the sources (cmake/Pack.cmake), and only what
# needs them has them: lub_compiler, and the shared library, which .NET plays with. The other players have src/no_libraries.c in their place
file(GLOB_RECURSE CS_LIB_SOURCES CONFIGURE_DEPENDS RELATIVE "${CMAKE_CURRENT_SOURCE_DIR}" "cs-lib/*.cs")
file(GLOB TCS_SYSTEM_SOURCES CONFIGURE_DEPENDS RELATIVE "${CMAKE_CURRENT_SOURCE_DIR}" "src/tcs-system/*.cs" "src/tcs-system/tcs/*.cs")
function(lub_pack_library name from out)
  add_custom_command(OUTPUT "${out}"
    COMMAND "${CMAKE_COMMAND}" "-DFILES=${ARGN}" -DFROM=${from} -DNAME=${name} -DWORK=${out}.d -DOUT=${out} -P "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Pack.cmake"
    WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}"
    DEPENDS ${ARGN} "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Pack.cmake"
    COMMENT "Packing ${from}"
    VERBATIM)
endfunction()
set(LIBRARY_PACKS_C "${CMAKE_CURRENT_BINARY_DIR}/cs_lib_pack.c" "${CMAKE_CURRENT_BINARY_DIR}/tcs_system_pack.c")
lub_pack_library(lub_cs_lib_pack cs-lib "${CMAKE_CURRENT_BINARY_DIR}/cs_lib_pack.c" ${CS_LIB_SOURCES})
lub_pack_library(lub_tcs_system_pack src/tcs-system "${CMAKE_CURRENT_BINARY_DIR}/tcs_system_pack.c" ${TCS_SYSTEM_SOURCES})
list(APPEND LUB_SOURCES src/files.c)
# --control (src/controller.h): every player that takes it runs the commands with the same code
list(APPEND LUB_SOURCES src/control.c src/controller.c)
# The command line of the players, the place a run writes (--state-dir), and the watchdog of the calls into the game
list(APPEND LUB_SOURCES src/player_args.c src/state_dir.c src/watchdog.c)
if(NOT LUB_WASM)
  list(APPEND LUB_SOURCES src/backend_sdlgpu.c)
  # Export backend (`lub export`, does not use the GPU). The page of `lub export web` makes the WebGPU device with the module that the pages of the site use
  set(WEB_DEVICE_PACK_C "${CMAKE_CURRENT_BINARY_DIR}/web_device_pack.c")
  add_custom_command(OUTPUT "${WEB_DEVICE_PACK_C}"
    COMMAND "${CMAKE_COMMAND}" -DFILES=web/lib/device.mjs -DFROM=web/lib -DNAME=lub_web_device_pack -DWORK=${CMAKE_CURRENT_BINARY_DIR}/web-device-pack
      -DOUT=${WEB_DEVICE_PACK_C} -P "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Pack.cmake"
    WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}"
    DEPENDS "${CMAKE_CURRENT_SOURCE_DIR}/web/lib/device.mjs" "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Pack.cmake"
    COMMENT "Packing the module that makes the WebGPU device"
    VERBATIM)
  list(APPEND LUB_SOURCES src/backend_export.c src/export_web.c "${WEB_DEVICE_PACK_C}")
  if(WIN32)
    # D3D12 backend ("d3d12", Windows default).
    list(APPEND LUB_SOURCES src/backend_d3d12.cpp)
    if(LUB_HAS_SLANG)
      # The HLSL of tcs to DXIL, with the dxcompiler.dll that comes with Slang
      list(APPEND LUB_SOURCES src/dxc.cpp)
    endif()
  endif()
  if(LUB_HAS_VULKAN)
    # Vulkan backend ("vulkan", Linux default; on Windows only when the SDK is detected).
    list(APPEND LUB_SOURCES src/backend_vulkan.c src/memory_blocks.c)
  endif()
  if(APPLE)
    # Metal backend ("metal", macOS / iOS default).
    list(APPEND LUB_SOURCES src/backend_metal.m)
    set_source_files_properties(src/backend_metal.m PROPERTIES
      COMPILE_OPTIONS "-fobjc-arc")
  endif()
endif()
if((CMAKE_SYSTEM_NAME STREQUAL "Linux" OR ANDROID) AND LUB_HAS_VULKAN)
  find_package(OpenXR REQUIRED CONFIG PATHS "${LUB_DEPS_PREFIX}" NO_DEFAULT_PATH NO_CMAKE_FIND_ROOT_PATH)
  list(APPEND LUB_SOURCES src/xr.c)
  set(LUB_HAS_OPENXR ON)
endif()
if(ANDROID)
  # Copy the APK data to internal storage (src/android.c)
  list(APPEND LUB_SOURCES src/android.c)
endif()
# The runtime itself is gathered into an object library, which both the player (lub) and the shared library (lub_shared, used by the .NET execution host via P/Invoke) link.
if(LUB_WASM)
  list(APPEND LUB_SOURCES src/webxr.c)
endif()
add_library(lub_objs OBJECT ${LUB_SOURCES})
if(LUB_HAS_OPENXR)
  target_compile_definitions(lub_objs PUBLIC LUB_HAS_OPENXR=1)
  target_link_libraries(lub_objs PUBLIC OpenXR::openxr_loader)
endif()
# A program that runs (src/player.h), those that it opens, the loop that runs it (src/run.h), and the functions of the engine that it calls
set(LUB_PLAYER_SOURCES src/player.c src/opened.c src/run.c src/gen/lub_glue.c)
# lub is a game made with `tcs c` when it gets the C of one, and else the player of lub, with the VM
set(LUB_GAME_C "" CACHE FILEPATH "The C file that `tcs c` made of a game: lub is this game")
set(LUB_GAME_APPS "" CACHE STRING "The games that this one opens, a list of <module>=<absolute path of a C file>: the module as the game calls it in App.Use, and what `tcs c` made of it")
if(LUB_GAME_C)
  # Every C file of tcs calls its program tcs_program, so those of the games that this one opens get a name of their own
  set(programs "${LUB_GAME_C}")
  set(modules "")
  set(names "")
  set(rows "")
  foreach(app IN LISTS LUB_GAME_APPS)
    string(REGEX MATCH "^([^=\"\\]+)=(.+)$" app_parts "${app}")
    set(module "${CMAKE_MATCH_1}")
    set(program "${CMAKE_MATCH_2}")
    if(NOT IS_ABSOLUTE "${program}")
      message(FATAL_ERROR "LUB_GAME_APPS: ${app} is not <module>=<absolute path of a C file>")
    elseif(module IN_LIST modules)
      message(FATAL_ERROR "LUB_GAME_APPS: ${module} is there twice")
    endif()
    list(APPEND modules "${module}")
    set(name tcs_program)
    if(NOT program STREQUAL LUB_GAME_C)
      list(APPEND programs "${program}")
      list(REMOVE_DUPLICATES programs)
      list(FIND programs "${program}" number)
      set(name tcs_program_${number})
      set_source_files_properties("${program}" PROPERTIES COMPILE_DEFINITIONS tcs_program=${name})
    endif()
    string(APPEND names "extern const TcsProgram ${name};\n")
    string(APPEND rows "    {\"${module}\", &${name}},\n")
  endforeach()
  set(linked_apps "// LUB_GAME_APPS of CMakeLists.txt\n#include \"linked.h\"\n${names}const LinkedApp linked_apps[] = {\n${rows}    {NULL, NULL}};\n")
  file(CONFIGURE OUTPUT linked_apps.c CONTENT "@linked_apps@" @ONLY)
  set(LUB_MAIN_SOURCES src/game_main.c src/linked.c src/no_libraries.c ${LUB_PLAYER_SOURCES} "${CMAKE_CURRENT_BINARY_DIR}/linked_apps.c" ${programs})
  if(ANDROID)
    # libmain.so loaded by SDLActivity (scripts/build-android.sh)
    add_library(lub SHARED ${LUB_MAIN_SOURCES})
    set_target_properties(lub PROPERTIES OUTPUT_NAME main)
  else()
    add_executable(lub ${LUB_MAIN_SOURCES})
  endif()
  target_link_libraries(lub PRIVATE lub_objs tcs-runtime)
elseif(ANDROID)
  message(FATAL_ERROR "The Android player is a game made with tcs c: set LUB_GAME_C")
elseif(NOT LUB_WASM)
  add_executable(lub src/main.c)
  target_link_libraries(lub PRIVATE lub_objs)
endif()

# What builds a project: its files (src/project.h, src/watch.h), and tcs in the process (src/compiler.h), which is the C that tcs makes of its own
# source. tcs on .NET (scripts/tcs.sh) makes it.
set(LUB_HAS_COMPILER OFF)
if(NOT ANDROID AND NOT CMAKE_SYSTEM_NAME STREQUAL "iOS")
  set(LUB_HAS_COMPILER ON)
endif()
if(LUB_HAS_COMPILER)
  if(WIN32)
    # The bash of Git for Windows, not the WSL launcher in System32
    find_program(BASH bash HINTS "$ENV{ProgramFiles}/Git/bin" REQUIRED)
  else()
    find_program(BASH bash REQUIRED)
  endif()
  # The paths are those of the repository, so that the command line stays short
  list(TRANSFORM TCS_SYSTEM_SOURCES PREPEND "--lib;" OUTPUT_VARIABLE TCS_SYSTEM_LIBRARY)
  file(GLOB TCS_SOURCES CONFIGURE_DEPENDS RELATIVE "${CMAKE_CURRENT_SOURCE_DIR}" "src/tcs/*/*.cs")
  list(FILTER TCS_SOURCES EXCLUDE REGEX "/dotnet/")
  # What else scripts/build-tcs-dotnet.sh builds tcs on .NET from
  file(GLOB TCS_DOTNET_SOURCES CONFIGURE_DEPENDS RELATIVE "${CMAKE_CURRENT_SOURCE_DIR}"
    "src/tcs/*.*" "src/tcs/dotnet/*.cs" "src/tcs-system/*.props" "src/tcs-system/*.globalconfig" "src/tcs-system/dotnet/*.cs")
  list(APPEND TCS_DOTNET_SOURCES Directory.Build.props global.json)
  set(TCS_C "${CMAKE_CURRENT_BINARY_DIR}/tcs.c")
  add_custom_command(OUTPUT "${TCS_C}"
    COMMAND "${BASH}" scripts/tcs.sh c "${TCS_C}" ${TCS_SYSTEM_LIBRARY} ${TCS_SOURCES}
    WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}"
    DEPENDS ${TCS_SYSTEM_SOURCES} ${TCS_SOURCES} ${TCS_DOTNET_SOURCES} scripts/tcs.sh scripts/build-tcs-dotnet.sh
    COMMENT "Turning tcs into C"
    VERBATIM)
  add_library(lub_compiler STATIC EXCLUDE_FROM_ALL src/compiler.c "${TCS_C}" src/project.c src/watch.c ${LIBRARY_PACKS_C})
  target_include_directories(lub_compiler PRIVATE src)
  target_link_libraries(lub_compiler PUBLIC tcs-runtime SDL3::SDL3)
  if(NOT MSVC)
    # Fast in a Debug build of lub too: every save waits for it
    set_source_files_properties("${TCS_C}" PROPERTIES COMPILE_OPTIONS -O2)
  endif()
endif()

# The player (include/lub/lub_player.h): runs a .tcsb, and with the compiler a .csproj. A player with C of its own links the same library.
add_subdirectory(src/tcs-vm)
include(cmake/LubVmPlayer.cmake)
set(LUB_VM_PLAYER_SOURCES ${LUB_PLAYER_SOURCES} src/launch.c src/launch_edit.c src/module.c src/extension.c src/debug.c)
add_library(lub_vm_player STATIC ${LUB_VM_PLAYER_SOURCES})
target_link_libraries(lub_vm_player PUBLIC lub_objs tcs-vm)
set(LUB_LIVE_PLAYER lub_vm_player)
if(LUB_WASM)
  # An exported game carries the player of the web, which is therefore one without the compiler. lider has one with it
  set(LUB_LIVE_PLAYER lub_live_player)
  add_library(lub_live_player STATIC EXCLUDE_FROM_ALL ${LUB_VM_PLAYER_SOURCES})
  target_link_libraries(lub_live_player PUBLIC lub_objs tcs-vm)
endif()
if(LUB_HAS_COMPILER)
  target_sources(${LUB_LIVE_PLAYER} PRIVATE src/live.c src/build_once.c)
  if(NOT LUB_WASM)
    target_sources(${LUB_LIVE_PLAYER} PRIVATE src/launch_export.c)
  endif()
  target_link_libraries(${LUB_LIVE_PLAYER} PUBLIC lub_compiler)
  target_compile_definitions(${LUB_LIVE_PLAYER} PUBLIC LUB_HAS_COMPILER=1)
endif()
if(LUB_WASM OR NOT LUB_HAS_COMPILER)
  target_sources(lub_vm_player PRIVATE src/no_libraries.c)
endif()

# lider (lider/), the editor that `lub edit` runs (src/launch_edit.c), is part of the players that compile: the native lub, and on the web lub_edit.
# lub_editor carries it: a pack (cmake/Pack.cmake) of its module, which tcs on .NET makes as it makes the C of tcs above, its project (the mounts it declares)
# and its font; what it asks of tcs (src/tcs_extension.c); and jamo, the kana-kanji conversion it calls (Rust, built with cargo; src/jamo_extension.c).
# Its dictionary is not in the pack: jamo maps it from a file, and it is made from mozc, outside this build (lider/scripts/build-dict.sh).
if(LUB_HAS_COMPILER AND NOT LUB_GAME_C)
  set(JAMO_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/third_party/jamo")
  if(NOT EXISTS "${JAMO_ROOT}/Cargo.toml")
    message(FATAL_ERROR "third_party/jamo is missing. Run: git submodule update --init")
  endif()
  set(JAMO_TARGET "" CACHE STRING "Rust target jamo-core is built for (empty: wasm32-unknown-emscripten on the web, else the host of rustc)")
  set(jamo_target "${JAMO_TARGET}")
  if(NOT jamo_target AND LUB_WASM)
    set(jamo_target wasm32-unknown-emscripten)
  elseif(NOT jamo_target)
    execute_process(COMMAND rustc -vV OUTPUT_VARIABLE rustc_info RESULT_VARIABLE rustc_result)
    if(NOT rustc_result EQUAL 0)
      message(FATAL_ERROR "lub needs Rust (rustc and cargo) for jamo, the kana-kanji conversion of lider")
    endif()
    string(REGEX MATCH "host: ([^\n]+)" _ "${rustc_info}")
    set(jamo_target "${CMAKE_MATCH_1}")
  endif()
  if(WIN32)
    set(JAMO_LIB "${CMAKE_CURRENT_BINARY_DIR}/jamo_core.lib")
  else()
    set(JAMO_LIB "${CMAKE_CURRENT_BINARY_DIR}/libjamo_core.a")
  endif()
  file(GLOB_RECURSE JAMO_SOURCES CONFIGURE_DEPENDS "${JAMO_ROOT}/jamo-core/src/*.rs")
  # JAMO_CACHE (environment): a directory that keeps the built library between builds (cmake/Jamo.cmake)
  add_custom_command(OUTPUT "${JAMO_LIB}"
    COMMAND "${CMAKE_COMMAND}" -DJAMO_ROOT=${JAMO_ROOT} -DTARGET=${jamo_target} -DCARGO_DIR=${CMAKE_CURRENT_BINARY_DIR}/jamo
      -DOUT=${JAMO_LIB} "-DCACHE=$ENV{JAMO_CACHE}" -P "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Jamo.cmake"
    DEPENDS ${JAMO_SOURCES} "${JAMO_ROOT}/Cargo.toml" "${JAMO_ROOT}/Cargo.lock" "${JAMO_ROOT}/jamo-core/Cargo.toml"
      "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Jamo.cmake"
    COMMENT "Building jamo-core (${jamo_target})"
    VERBATIM)
  add_custom_target(lub_jamo DEPENDS "${JAMO_LIB}")

  # The paths are those of the repository, so that the command line stays short
  file(GLOB_RECURSE LIDER_SOURCES CONFIGURE_DEPENDS RELATIVE "${CMAKE_CURRENT_SOURCE_DIR}" "lider/src/*.cs")
  list(FILTER LIDER_SOURCES EXCLUDE REGEX "/(bin|obj)/")
  list(TRANSFORM CS_LIB_SOURCES PREPEND "--lib;" OUTPUT_VARIABLE LIDER_LIBRARY)
  # What lider gives the GPU is written for every backend that this lub may draw with (shader_targets in src/api_gfx.c)
  if(LUB_WASM)
    set(LIDER_FORMS --gpu wgsl)
  elseif(APPLE)
    set(LIDER_FORMS --gpu msl --gpu spirv)
  elseif(WIN32)
    set(LIDER_FORMS --gpu hlsl --gpu spirv)
  else()
    set(LIDER_FORMS --gpu spirv)
  endif()
  set(LIDER_PACK_DIR "${CMAKE_CURRENT_BINARY_DIR}/lider-pack")
  set(LIDER_PACKED "${LIDER_PACK_DIR}/Lider.tcsb" "${LIDER_PACK_DIR}/Lider.csproj" "${LIDER_PACK_DIR}/data/UDEVGothic-Regular.ttf")
  add_custom_command(OUTPUT "${LIDER_PACK_DIR}/Lider.tcsb"
    COMMAND "${BASH}" scripts/tcs.sh vm "${LIDER_PACK_DIR}/Lider.tcsb" ${LIDER_FORMS} ${TCS_SYSTEM_LIBRARY} ${LIDER_LIBRARY} ${LIDER_SOURCES}
    WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}"
    # After the C of tcs, which is made anew whenever tcs changes: scripts/tcs.sh then builds tcs on .NET, and two of it must not do that at once
    DEPENDS ${LIDER_SOURCES} ${CS_LIB_SOURCES} ${TCS_SYSTEM_SOURCES} "${TCS_C}"
    COMMENT "Building lider (Lider.tcsb)"
    VERBATIM)
  add_custom_command(OUTPUT "${LIDER_PACK_DIR}/Lider.csproj" "${LIDER_PACK_DIR}/data/UDEVGothic-Regular.ttf"
    COMMAND "${CMAKE_COMMAND}" -E copy lider/src/Lider.csproj "${LIDER_PACK_DIR}/Lider.csproj"
    COMMAND "${CMAKE_COMMAND}" -E copy lider/src/data/UDEVGothic-Regular.ttf "${LIDER_PACK_DIR}/data/UDEVGothic-Regular.ttf"
    WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}"
    DEPENDS lider/src/Lider.csproj lider/src/data/UDEVGothic-Regular.ttf
    VERBATIM)
  set(LIDER_PACK_C "${CMAKE_CURRENT_BINARY_DIR}/lider_pack.c")
  add_custom_command(OUTPUT "${LIDER_PACK_C}"
    COMMAND "${CMAKE_COMMAND}" "-DFILES=${LIDER_PACKED}" -DFROM=${LIDER_PACK_DIR} -DNAME=lub_lider_pack
      -DWORK=${CMAKE_CURRENT_BINARY_DIR}/lider-pack-gz -DOUT=${LIDER_PACK_C} -P "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Pack.cmake"
    DEPENDS ${LIDER_PACKED} "${CMAKE_CURRENT_SOURCE_DIR}/cmake/Pack.cmake"
    COMMENT "Packing lider"
    VERBATIM)

  # On the web, only the editor builds it (rustup's wasm32-unknown-emscripten and the tcs compiler), so a plain web build needs neither
  if(LUB_WASM)
    add_library(lub_editor STATIC EXCLUDE_FROM_ALL src/jamo_extension.c src/tcs_extension.c "${LIDER_PACK_C}")
  else()
    add_library(lub_editor STATIC src/jamo_extension.c src/tcs_extension.c "${LIDER_PACK_C}")
  endif()
  add_dependencies(lub_editor lub_jamo)
  set_source_files_properties(src/jamo_extension.c src/tcs_extension.c PROPERTIES COMPILE_DEFINITIONS LUB_EXTENSION_LINKED)
  target_include_directories(lub_editor PRIVATE "${JAMO_ROOT}/jamo-core/include")
  target_link_libraries(lub_editor PUBLIC ${LUB_LIVE_PLAYER} "${JAMO_LIB}")
  target_compile_definitions(lub_editor INTERFACE LUB_EDITOR=1)
  if(UNIX AND NOT APPLE AND NOT LUB_WASM)
    target_link_libraries(lub_editor PUBLIC pthread dl m)
    # The std of Rust comes with its debug information, which a Release lub (built without -g) does not carry
    target_link_options(lub_editor INTERFACE $<$<CONFIG:Release>:LINKER:--strip-debug>)
  elseif(WIN32)
    # What jamo-core (Rust's std) calls on Windows; WaitOnAddress and others are in synchronization
    target_link_libraries(lub_editor PUBLIC ws2_32 userenv ntdll bcrypt synchronization)
  endif()
endif()

if(LUB_WASM)
  # The player of the web, and the one with lider in it, in edit/lub.{js,wasm}. tcs calls itself for what is inside of what it
  # reads, so its stack is larger
  add_executable(lub_vm src/main.c)
  target_link_libraries(lub_vm PRIVATE lub_vm_player)
  if(TARGET lub_editor)
    add_executable(lub_edit EXCLUDE_FROM_ALL src/main.c)
    target_link_libraries(lub_edit PRIVATE lub_editor)
    lub_vm_player_link_options(lub_edit "${CMAKE_CURRENT_BINARY_DIR}/edit")
    target_link_options(lub_edit PRIVATE -sSTACK_SIZE=8388608)
  endif()
elseif(NOT LUB_GAME_C)
  target_link_libraries(lub PRIVATE lub_vm_player)
  if(TARGET lub_editor)
    target_link_libraries(lub PRIVATE lub_editor)
  endif()
endif()
if(CMAKE_SYSTEM_NAME STREQUAL "iOS" AND TARGET lub)
  # The iOS player is an app bundle.
  # .tcsb, data, and cache/shader/ are placed inside the bundle (the tests of label ios in tests/lub-test).
  # Info.plist is written with CMake variables, so both the Xcode and Ninja generators produce the same bundle.
  set_target_properties(lub PROPERTIES
    MACOSX_BUNDLE TRUE
    MACOSX_BUNDLE_INFO_PLIST "${CMAKE_CURRENT_SOURCE_DIR}/src/ios/Info.plist"
    MACOSX_BUNDLE_GUI_IDENTIFIER "dev.neguse.lub"
    MACOSX_BUNDLE_BUNDLE_NAME "lub"
    XCODE_ATTRIBUTE_PRODUCT_BUNDLE_IDENTIFIER "dev.neguse.lub")
endif()
if(LUB_HAS_VULKAN)
  target_compile_definitions(lub_objs PUBLIC LUB_HAS_VULKAN=1)
endif()
if(NOT LUB_WASM AND NOT ANDROID)
  add_library(lub_shared SHARED ${LIBRARY_PACKS_C})
  target_link_libraries(lub_shared PRIVATE lub_objs)
  set_target_properties(lub_shared PROPERTIES OUTPUT_NAME lub)
  if(WIN32)
    # Make LUB_API in include/lub/lub_api.h dllexport
    target_compile_definitions(lub_objs PUBLIC LUB_BUILD_SHARED)
  endif()
endif()

# Where the libraries that lub loads at run time go: beside the program, or beside the shared library when there is none
if(TARGET lub)
  set(LUB_MAIN lub)
else()
  set(LUB_MAIN lub_shared)
endif()

target_include_directories(lub_objs PUBLIC
  include
  third_party/slang/include
  third_party/stb
  third_party/cgltf
  third_party/miniaudio
  third_party/imgui
  src
)
# The backend index buffer is fixed to u32, so make ImDrawIdx 32-bit.
target_compile_definitions(lub_objs PUBLIC ImDrawIdx=unsigned)
if(LUB_HAS_SLANG)
  target_link_directories(lub_objs PUBLIC "${SLANG_ROOT}/lib")
endif()
# Generator version folded into the shader cache key (the same value for players without Slang)
target_compile_definitions(lub_objs PRIVATE
  LUB_SLANG_VERSION="${SLANG_VERSION}")
if(LUB_NO_SLANG)
  target_compile_definitions(lub_objs PUBLIC LUB_NO_SLANG)
endif()
if(WIN32 AND LUB_HAS_SLANG)
  target_compile_definitions(lub_objs PRIVATE LUB_HAS_DXC)
  target_include_directories(lub_objs PRIVATE "${LUB_DXC_INCLUDE}")
endif()

target_link_libraries(lub_objs PUBLIC
  SDL3::SDL3
  box2d::box2d
  box3d::box3d
  tess2
)
if(LUB_HAS_SLANG)
  target_link_libraries(lub_objs PUBLIC slang)
endif()
if(UNIX AND NOT LUB_WASM)
  # libm for the C math functions (Linux/Mac).
  # Under emscripten the libc already provides it.
  target_link_libraries(lub_objs PUBLIC m)
endif()
if(WIN32)
  # d3d12/dxgi/dxguid for the d3d12 backend (all OS-provided).
  target_link_libraries(lub_objs PUBLIC d3d12 dxgi dxguid)
endif()
if(LUB_HAS_VULKAN)
  target_link_libraries(lub_objs PUBLIC Vulkan::Vulkan)
endif()
if(APPLE)
  target_link_libraries(lub_objs PUBLIC
    "-framework Metal" "-framework QuartzCore" "-framework Foundation")
  if(CMAKE_GENERATOR STREQUAL "Xcode")
    # The Xcode generator links a target whose own sources are all C
    # (main.c) without the C++ runtime that lub_objs needs.
    target_link_libraries(lub_objs PUBLIC c++)
  endif()
endif()
if(CMAKE_SYSTEM_NAME STREQUAL "iOS")
  # miniaudio drives AVAudioSession on iOS, which needs Objective-C.
  set_source_files_properties(src/miniaudio_impl.c PROPERTIES LANGUAGE OBJC)
  target_link_libraries(lub_objs PUBLIC
    "-framework AVFoundation" "-framework AudioToolbox" "-framework CoreAudio")
endif()
if(UNIX AND NOT APPLE AND NOT LUB_WASM AND NOT ANDROID)
  # Slang's prebuilt shared libs live next to the source tree; make them
  # discoverable at runtime so the smoke test doesn't need LD_LIBRARY_PATH.
  set_target_properties(${LUB_MAIN} lub_shared PROPERTIES
      BUILD_RPATH "${SLANG_ROOT}/lib"
      INSTALL_RPATH "${SLANG_ROOT}/lib"
  )
endif()
if(WIN32)
  # lub.exe links the same objects as lub.dll, whose C API is dllexport, so
  # MSVC also writes an import library for the exe. Keep it apart from
  # lub.dll's lub.lib / lub.exp: both targets link into the same directory,
  # possibly at the same time, and a shared name is a build race
  # (LNK1104 cannot open file 'lub.exp').
  if(TARGET lub)
    set_target_properties(lub PROPERTIES ENABLE_EXPORTS ON ARCHIVE_OUTPUT_NAME lub_exe)
  endif()
  # Agility SDK headers ahead of the Windows SDK ones, so D3D12_SDK_VERSION is
  # the shipped runtime's.
  target_include_directories(lub_objs BEFORE PUBLIC "${LUB_AGILITY_ROOT}/build/native/include")
  # On Windows the Slang runtime is a set of DLLs in ${SLANG_ROOT}/bin/.
  # Copy them next to lub.exe so it can resolve them at runtime without
  # putting ${SLANG_ROOT}/bin on PATH.
  add_custom_command(TARGET ${LUB_MAIN} POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_directory
      "${SLANG_ROOT}/bin"
      "$<TARGET_FILE_DIR:${LUB_MAIN}>"
    VERBATIM)
  # Agility SDK runtime under D3D12/ (where the D3D12SDKPath export points).
  # d3d12SDKLayers.dll is its debug layer; it stays out of shipped builds.
  add_custom_command(TARGET ${LUB_MAIN} POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E make_directory "$<TARGET_FILE_DIR:${LUB_MAIN}>/D3D12"
    COMMAND ${CMAKE_COMMAND} -E copy_if_different
      "${LUB_AGILITY_ROOT}/build/native/bin/${LUB_WIN_ARCH}/D3D12Core.dll"
      "${LUB_AGILITY_ROOT}/build/native/bin/${LUB_WIN_ARCH}/d3d12SDKLayers.dll"
      "$<TARGET_FILE_DIR:${LUB_MAIN}>/D3D12"
    VERBATIM)
  if(LUB_FETCH_WARP)
    add_custom_command(TARGET ${LUB_MAIN} POST_BUILD
      COMMAND ${CMAKE_COMMAND} -E copy_if_different
        "${LUB_WARP_ROOT}/build/native/bin/${LUB_WIN_ARCH}/d3d10warp.dll"
        "$<TARGET_FILE_DIR:${LUB_MAIN}>"
      VERBATIM)
  endif()
  # SDL3 builds as a shared library; copy the import-side DLL too.
  add_custom_command(TARGET ${LUB_MAIN} POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_if_different
      "$<TARGET_FILE:SDL3::SDL3>"
      "$<TARGET_FILE_DIR:${LUB_MAIN}>"
    VERBATIM)
endif()
if(CMAKE_C_COMPILER_ID MATCHES "GNU|Clang")
  foreach(t lub_objs lub)
    if(TARGET ${t})
      target_compile_options(${t} PRIVATE
        $<$<COMPILE_LANGUAGE:C>:-Wall -Wextra -Wpedantic>
        $<$<COMPILE_LANGUAGE:CXX>:-Wall -Wextra>
      )
    endif()
  endforeach()
  # Warnings in miniaudio itself cannot be fixed on our side, so suppress them only in the implementation TU.
  set_source_files_properties(src/miniaudio_impl.c PROPERTIES COMPILE_OPTIONS "-w")
endif()


# Emscripten: WebGPU. No ASYNCIFY: nothing waits inside a frame on web (shader
# compile calls slang-wasm synchronously, GPU results are waited for at the
# frame boundary).
#
# WebGPU is wired up through the `emdawnwebgpu` emscripten port (Dawn's
# Chrome/Node-compatible WGPU header set). The header `webgpu/webgpu.h` is
# referenced from backend_webgpu.c; the port supplies both the
# header at compile time and the JS glue at link time (lub_vm_player_link_options).
# -sUSE_WEBGPU=1 alone is no longer enough on Emscripten >= 3.1.61.
if(LUB_WASM)
  # The port is auto-fetched against the active emsdk's manifest, so the
  # header ABI can shift if the SDK is upgraded.
  #
  # Tested with: emsdk 5.0.2 (emcc 5.0.2 / dc80f645ee70178c11666de0c3860d9e064d50e4).
  # If you upgrade emsdk and wgpu* calls suddenly stop compiling or
  # render-paths regress, revert to this SDK version or update backend_webgpu.c
  # to track the newer Dawn ABI.
  target_compile_options(lub_objs PUBLIC --use-port=emdawnwebgpu)
  # The tcs VM player is vm/lub.{js,wasm} (read by the web site's player page and by export)
  if(TARGET lub_vm)
    lub_vm_player_link_options(lub_vm "${CMAKE_CURRENT_BINARY_DIR}/vm")
  endif()
  # A game made with tcs c is lub.{js,wasm} in the build dir
  if(TARGET lub)
    lub_vm_player_link_options(lub "${CMAKE_CURRENT_BINARY_DIR}")
  endif()
endif()

if(LUB_HAS_COMPILER AND NOT LUB_WASM)
  add_executable(lub_compiler_smoke tests/c/compiler_smoke.c)
  target_link_libraries(lub_compiler_smoke PRIVATE lub_compiler)
  add_executable(lub_project_smoke tests/c/project_smoke.c src/files.c src/csproj.c src/path_util.c)
  target_link_libraries(lub_project_smoke PRIVATE lub_compiler)
endif()
# C-side smoke tests (native only).
if(LUB_HAS_OPENXR)
  add_executable(lub_xr_math_smoke tests/c/xr_math_smoke.c src/no_libraries.c)
  target_link_libraries(lub_xr_math_smoke PRIVATE lub_objs)
  target_include_directories(lub_xr_math_smoke PRIVATE third_party/openxr/src/common)
  if(NOT ANDROID)
    # What the OpenXR loader opens instead of the runtime of a headset (tests/lub-test/Tests/Xr.cs)
    add_library(lub_openxr_runtime MODULE tests/c/openxr_runtime.c)
    target_link_libraries(lub_openxr_runtime PRIVATE OpenXR::headers Vulkan::Headers)
  endif()
endif()
if(CMAKE_SYSTEM_NAME STREQUAL "Linux")
  # What miniaudio opens instead of the sound libraries of the machine (tests/lub-test/Tests/Sound.cs)
  add_library(lub_sound_service MODULE tests/c/sound_service.c)
  add_executable(lub_audio_device_smoke tests/c/audio_device_smoke.c src/no_libraries.c)
  target_link_libraries(lub_audio_device_smoke PRIVATE lub_objs)
endif()
if(NOT LUB_WASM)
  # The file layer (src/files.h)
  add_executable(lub_files_smoke
    tests/c/files_smoke.c
    src/files.c
    src/path_util.c
    ${LIBRARY_PACKS_C}
  )
  target_link_libraries(lub_files_smoke PRIVATE SDL3::SDL3)

  add_executable(lub_pixel_format_smoke
    tests/c/pixel_format_smoke.c
    src/pixel_format.c
  )
  target_include_directories(lub_pixel_format_smoke PRIVATE src include)

  add_executable(lub_physics_box2d_smoke
    tests/c/physics_box2d_smoke.c
    src/physics_box2d.c
    src/versions.c
    src/api_core.c
    src/digest.c
  )
  target_link_libraries(lub_physics_box2d_smoke PRIVATE
    SDL3::SDL3
    box2d::box2d
  )
  if(UNIX AND NOT APPLE)
    target_link_libraries(lub_physics_box2d_smoke PRIVATE m)
  endif()
  target_include_directories(lub_physics_box2d_smoke PRIVATE src include)

  add_executable(lub_physics_box3d_smoke
    tests/c/physics_box3d_smoke.c
    src/physics_box3d.c
    src/versions.c
    src/api_core.c
    src/digest.c
  )
  target_link_libraries(lub_physics_box3d_smoke PRIVATE
    SDL3::SDL3
    box3d::box3d
  )
  if(UNIX AND NOT APPLE)
    target_link_libraries(lub_physics_box3d_smoke PRIVATE m)
  endif()
  target_include_directories(lub_physics_box3d_smoke PRIVATE src include)

  add_executable(lub_surfacenets_smoke
    tests/c/surfacenets_smoke.c
    src/surfacenets.c
  )
  if(UNIX AND NOT APPLE)
    target_link_libraries(lub_surfacenets_smoke PRIVATE m)
  endif()
  target_include_directories(lub_surfacenets_smoke PRIVATE src include)

  add_executable(lub_sdf_smoke
    tests/c/sdf_smoke.c
    src/sdf.c
    src/surfacenets.c
  )
  if(UNIX AND NOT APPLE)
    target_link_libraries(lub_sdf_smoke PRIVATE m)
  endif()
  target_include_directories(lub_sdf_smoke PRIVATE src include)

  add_executable(lub_resources_smoke
    tests/c/resources_smoke.c
    src/resources.c
    src/versions.c
  )
  target_include_directories(lub_resources_smoke PRIVATE src include)

  add_executable(lub_memory_blocks_smoke
    tests/c/memory_blocks_smoke.c
    src/memory_blocks.c
  )
  target_include_directories(lub_memory_blocks_smoke PRIVATE src)

  add_executable(lub_pages_smoke tests/c/pages_smoke.c src/pages.c)
  target_include_directories(lub_pages_smoke PRIVATE src)

  add_executable(lub_content_hash_smoke
    tests/c/content_hash_smoke.c
    src/content_hash.c
  )
  target_include_directories(lub_content_hash_smoke PRIVATE src)

  add_executable(lub_use_buffer_smoke tests/c/use_buffer_smoke.c src/no_libraries.c)
  target_link_libraries(lub_use_buffer_smoke PRIVATE lub_objs)

  add_executable(lub_audio_smoke tests/c/audio_smoke.c src/no_libraries.c)
  target_link_libraries(lub_audio_smoke PRIVATE lub_objs)

  add_executable(lub_gamepad_smoke tests/c/gamepad_smoke.c src/no_libraries.c)
  target_link_libraries(lub_gamepad_smoke PRIVATE lub_objs)

  add_executable(lub_window_input_smoke tests/c/window_input_smoke.c src/no_libraries.c)
  target_link_libraries(lub_window_input_smoke PRIVATE lub_objs)

  add_executable(lub_app_name_smoke tests/c/app_name_smoke.c src/no_libraries.c)
  target_link_libraries(lub_app_name_smoke PRIVATE lub_objs)

endif()

if(LUB_HAS_SLANG)
  # Buffer layout smoke: StructuredBuffer element structs must pack the same
  # on every target (shader.cpp rejects the rest). Compiles through the
  # SPIR-V (SDL_GPU) target on every platform.
  add_executable(lub_shader_layout_smoke
    tests/c/shader_layout_smoke.c
    src/shader.cpp
    src/spirv_layout.c
    src/shader_cache.c
  )
  target_include_directories(lub_shader_layout_smoke PRIVATE
    src
    third_party/slang/include
  )
  target_link_directories(lub_shader_layout_smoke PRIVATE "${SLANG_ROOT}/lib")
  target_link_libraries(lub_shader_layout_smoke PRIVATE slang SDL3::SDL3)
  # Where dxcompiler does not ship, the test has a stand-in for src/dxc.cpp
  target_compile_definitions(lub_shader_layout_smoke PRIVATE LUB_HAS_DXC)
  if(UNIX AND NOT APPLE)
    set_target_properties(lub_shader_layout_smoke PROPERTIES
      BUILD_RPATH "${SLANG_ROOT}/lib")
  endif()
  if(WIN32)
    target_sources(lub_shader_layout_smoke PRIVATE src/dxc.cpp)
    target_include_directories(lub_shader_layout_smoke PRIVATE "${LUB_DXC_INCLUDE}")
    add_dependencies(lub_shader_layout_smoke ${LUB_MAIN}) # slang DLLs land via its post-build copy
  endif()

  # DXIL compile smoke (Windows only; needs dxcompiler.dll from the
  # DXC fetch above, resolved from the build dir where the slang DLLs are
  # copied post-build of lub).
  if(WIN32)
    add_executable(lub_shader_d3d12_smoke
      tests/c/shader_d3d12_smoke.c
      src/shader.cpp
      src/dxc.cpp
      src/spirv_layout.c
      src/shader_cache.c
    )
    target_include_directories(lub_shader_d3d12_smoke PRIVATE
      src
      third_party/slang/include
      "${LUB_DXC_INCLUDE}"
    )
    target_compile_definitions(lub_shader_d3d12_smoke PRIVATE LUB_HAS_DXC)
    target_link_directories(lub_shader_d3d12_smoke PRIVATE "${SLANG_ROOT}/lib")
    target_link_libraries(lub_shader_d3d12_smoke PRIVATE slang SDL3::SDL3)
    add_dependencies(lub_shader_d3d12_smoke ${LUB_MAIN}) # slang DLLs land via its post-build copy
  endif()
endif()

# Write out the build tree targets so that outside projects can use the player library (lub::lub_vm_player) via find_package(lub).
# Users pass this build directory as lub_DIR (example: tests/cmake/player).
# lubConfig.cmake searches for the third-party libraries in <build>/deps/.
set(LUB_EXPORT_TARGETS lub_vm_player lub_objs tcs-vm tcs-runtime tess2)
if(LUB_HAS_COMPILER AND NOT LUB_WASM)
  list(APPEND LUB_EXPORT_TARGETS lub_compiler)
endif()
export(TARGETS ${LUB_EXPORT_TARGETS} NAMESPACE lub:: FILE "${CMAKE_CURRENT_BINARY_DIR}/lubTargets.cmake")
configure_file(cmake/lubConfig.cmake.in "${CMAKE_CURRENT_BINARY_DIR}/lubConfig.cmake" @ONLY)
