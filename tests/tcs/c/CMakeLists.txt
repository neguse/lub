# The tests of the runtime and of the tcs VM that are written in C.
#   cmake -S tests/tcs/c -B build-tcs-c -G Ninja && cmake --build build-tcs-c && ctest --test-dir build-tcs-c
cmake_minimum_required(VERSION 3.20)
project(tcs-c-tests C)
option(TCS_SANITIZE "Build with the address and undefined behaviour sanitizers" ON)
if(TCS_SANITIZE)
  add_compile_options(-fsanitize=address,undefined -fno-sanitize-recover=undefined -fno-omit-frame-pointer -g -O1)
  add_link_options(-fsanitize=address,undefined)
endif()
if(NOT MSVC)
  add_compile_options(-Wall -Wextra)
endif()
enable_testing()
add_subdirectory(../../../src/tcs-runtime tcs-runtime)

function(tcs_test name library)
  add_executable(${name} ${name}.c)
  set_target_properties(${name} PROPERTIES C_STANDARD 17)
  target_link_libraries(${name} PRIVATE ${library})
  add_test(NAME ${name} COMMAND ${name})
endfunction()

tcs_test(heap_test tcs-runtime)
