# Builds jamo-core (third_party/jamo, Rust) as a static library with cargo, for the kana-kanji conversion of lider (src/jamo_extension.c).
# With CACHE, a library built before for the same jamo commit, Rust target and rustc is copied from there and cargo is not run,
# and a library cargo builds is left there (CI keeps CACHE between runs; the caller names it so that a change of any of the three misses).
#   cmake -DJAMO_ROOT=<third_party/jamo> -DTARGET=<Rust target> -DCARGO_DIR=<cargo's target directory> -DOUT=<library> [-DCACHE=<dir>] -P Jamo.cmake
get_filename_component(name "${OUT}" NAME)
file(TO_CMAKE_PATH "${CACHE}" CACHE)
if(CACHE AND EXISTS "${CACHE}/${name}")
  file(COPY_FILE "${CACHE}/${name}" "${OUT}")
  return()
endif()
execute_process(
  COMMAND "${CMAKE_COMMAND}" -E env CARGO_TARGET_DIR=${CARGO_DIR}
    cargo rustc --manifest-path "${JAMO_ROOT}/Cargo.toml" -p jamo-core --release --target ${TARGET} --crate-type staticlib
  RESULT_VARIABLE result)
if(NOT result EQUAL 0)
  message(FATAL_ERROR "cargo could not build jamo-core for ${TARGET} (lub needs cargo; for the web, rustup's ${TARGET})")
endif()
file(COPY_FILE "${CARGO_DIR}/${TARGET}/release/${name}" "${OUT}")
if(CACHE)
  file(MAKE_DIRECTORY "${CACHE}")
  file(COPY_FILE "${OUT}" "${CACHE}/${name}")
endif()
