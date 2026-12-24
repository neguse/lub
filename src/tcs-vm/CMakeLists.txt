# tcs-vm: loads the modules that tcs writes and runs them on tcs-runtime (src/tcs-runtime).
set(TCS_VM_LIBRARY ${CMAKE_CURRENT_BINARY_DIR}/vm_library.c)
file(GLOB_RECURSE TCS_VM_DECLARATIONS CONFIGURE_DEPENDS
  ${CMAKE_CURRENT_SOURCE_DIR}/../tcs-system/*.ref.cs)
add_custom_command(OUTPUT ${TCS_VM_LIBRARY}
  COMMAND ${CMAKE_COMMAND} -DSYSTEM=${CMAKE_CURRENT_SOURCE_DIR}/../tcs-system
    -DOUT=${TCS_VM_LIBRARY} -P ${CMAKE_CURRENT_SOURCE_DIR}/library.cmake
  DEPENDS library.cmake ${TCS_VM_DECLARATIONS}
  VERBATIM)
add_library(tcs-vm STATIC vm_read.c vm_code.c vm_run.c vm_plan.c
            vm_move.c vm_watch.c ${TCS_VM_LIBRARY})
set_target_properties(tcs-vm PROPERTIES C_STANDARD 17 C_STANDARD_REQUIRED ON C_EXTENSIONS ON)
target_include_directories(tcs-vm PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})
target_link_libraries(tcs-vm PUBLIC tcs-runtime)
# Fused multiply-add stays off, as in tcs-runtime. A register is read as whatever its instruction says, so types can not tell what is where.
if(MSVC)
  target_compile_options(tcs-vm PRIVATE /fp:precise)
else()
  target_compile_options(tcs-vm PRIVATE -ffp-contract=off -fno-fast-math -fno-strict-aliasing)
endif()

# tcs-vm-run: runs the Main of a module.
add_executable(tcs-vm-run EXCLUDE_FROM_ALL main.c)
set_target_properties(tcs-vm-run PROPERTIES C_STANDARD 17 C_STANDARD_REQUIRED ON)
target_link_libraries(tcs-vm-run PRIVATE tcs-vm)
