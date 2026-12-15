# The lider player (native/main.c): statically links lider's native extensions (kana-kanji conversion, file system operations) and lub's tcs compiler into the lub player library.
# The lub build is used through find_package(lub) (lub_DIR is the lub build directory). Called by scripts/build-player.sh.
# The web output is build/player-web/web/lub.{js,wasm}.
# Requirements: cargo (for the web, rustup's wasm32-unknown-emscripten).
cmake_minimum_required(VERSION 3.22)
project(lider_player C CXX)

set(JAMO_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/../../third_party/jamo" CACHE PATH "jamo のソース")
if(NOT CMAKE_BUILD_TYPE AND NOT CMAKE_CONFIGURATION_TYPES)
  set(CMAKE_BUILD_TYPE Release)
endif()

find_package(lub REQUIRED CONFIG)

# Builds jamo-core (Rust) as a static library
# When building for another machine, pass the Rust target with -DJAMO_TARGET= (e.g. aarch64-unknown-linux-gnu)
set(JAMO_TARGET "" CACHE STRING "jamo-core を build する Rust の target (空なら、web は wasm32-unknown-emscripten、ほかは rustc の host)")
if(NOT JAMO_TARGET)
  if(EMSCRIPTEN)
    set(JAMO_TARGET wasm32-unknown-emscripten)
  else()
    execute_process(COMMAND rustc -vV OUTPUT_VARIABLE _rustc_info)
    string(REGEX MATCH "host: ([^\n]+)" _host "${_rustc_info}")
    set(JAMO_TARGET "${CMAKE_MATCH_1}")
  endif()
endif()
# If a prebuilt jamo-core exists, links it (built from the same jamo commit, Rust target and rustc; cargo is not run)
set(JAMO_PREBUILT "" CACHE FILEPATH "build 済みの jamo-core の static library (空なら cargo で build する)")
if(JAMO_PREBUILT)
  set(JAMO_LIB "${JAMO_PREBUILT}")
  add_custom_target(lider_jamo_core)
else()
  set(JAMO_CARGO_DIR "${CMAKE_CURRENT_BINARY_DIR}/jamo")
  if(WIN32)
    set(JAMO_LIB "${JAMO_CARGO_DIR}/${JAMO_TARGET}/release/jamo_core.lib")
  else()
    set(JAMO_LIB "${JAMO_CARGO_DIR}/${JAMO_TARGET}/release/libjamo_core.a")
  endif()
  add_custom_command(OUTPUT "${JAMO_LIB}"
    COMMAND ${CMAKE_COMMAND} -E env CARGO_TARGET_DIR=${JAMO_CARGO_DIR}
      cargo rustc --manifest-path "${JAMO_ROOT}/Cargo.toml" -p jamo-core --release
      --target ${JAMO_TARGET} --crate-type staticlib
    COMMENT "Building jamo-core (${JAMO_TARGET})"
    VERBATIM)
  add_custom_target(lider_jamo_core DEPENDS "${JAMO_LIB}")
endif()

add_executable(lider_player main.c jamo/vm_jamo.c fs/vm_fs.c)
add_dependencies(lider_player lider_jamo_core)
set_source_files_properties(jamo/vm_jamo.c PROPERTIES
  COMPILE_DEFINITIONS lub_vm_extension=lub_vm_extension_jamo)
set_source_files_properties(fs/vm_fs.c PROPERTIES
  COMPILE_DEFINITIONS lub_vm_extension=lub_vm_extension_fs)
target_include_directories(lider_player PRIVATE "${JAMO_ROOT}/jamo-core/include")
# The tcs compiler is lub's (lub::lub_compiler, registered from main.c). The web lub build makes it only when asked (scripts/build-player.sh)
target_link_libraries(lider_player PRIVATE lub::lub_vm_player lub::lub_compiler "${JAMO_LIB}")
if(UNIX AND NOT APPLE AND NOT EMSCRIPTEN)
  target_link_libraries(lider_player PRIVATE pthread dl m)
elseif(WIN32)
  # Windows libraries used by jamo-core (Rust std). WaitOnAddress and others are in synchronization
  target_link_libraries(lider_player PRIVATE ws2_32 userenv ntdll bcrypt synchronization)
endif()
# The web build uses the same settings and names as the lub player (web/lub.{js,wasm,data})
lub_vm_player_link_options(lider_player "${CMAKE_CURRENT_BINARY_DIR}/web")
# The tcs compiler recurses deeply, so the web stack is enlarged
if(EMSCRIPTEN)
  target_link_options(lider_player PRIVATE -sSTACK_SIZE=8388608)
endif()
