# tcs-runtime: what every TinyC# program needs of C, under the tcs VM and as the C of `tcs c`: the heap, the calls from the host, the
# functions of the standard library that are written in C.
# Fused multiply-add and fast-math stay off: every machine gives the same bits.
file(GLOB TCS_RUNTIME_SOURCES CONFIGURE_DEPENDS
  ${CMAKE_CURRENT_SOURCE_DIR}/*.c
  ${CMAKE_CURRENT_SOURCE_DIR}/fmt/*.c
  ${CMAKE_CURRENT_SOURCE_DIR}/math/*.c
  ${CMAKE_CURRENT_SOURCE_DIR}/utf8/*.c)
add_library(tcs-runtime STATIC ${TCS_RUNTIME_SOURCES})
set_target_properties(tcs-runtime PROPERTIES C_STANDARD 17 C_STANDARD_REQUIRED ON)
target_include_directories(tcs-runtime PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})
if(MSVC)
  target_compile_options(tcs-runtime PRIVATE /fp:precise)
else()
  target_compile_options(tcs-runtime PRIVATE -ffp-contract=off -fno-fast-math)
  target_link_libraries(tcs-runtime PUBLIC m)
endif()
