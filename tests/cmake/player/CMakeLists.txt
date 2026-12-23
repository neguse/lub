# Check that a project outside lub can build its own player with find_package(lub), with C and C++ of its own for the game linked in.
# The player itself is once a file of C and once one of C++.
# cmake -S tests/cmake/player -B <out> -Dlub_DIR=<lub build directory>
# <out>/export_player tests/vm/extension/game/Game.csproj
cmake_minimum_required(VERSION 3.22)
project(lub_export_player C CXX)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
find_package(lub REQUIRED CONFIG)
set(game ../../vm/extension/game)
function(add_player name main)
  add_executable(${name} ${main} ${game}/ext.c ${game}/cpp.cpp)
  target_compile_definitions(${name} PRIVATE LUB_EXTENSION_LINKED)
  if(CMAKE_C_COMPILER_ID MATCHES "GNU|Clang")
    target_compile_options(${name} PRIVATE -Wall -Wextra -Werror)
  endif()
  target_link_libraries(${name} PRIVATE lub::lub_vm_player)
  lub_vm_player_link_options(${name} "${CMAKE_CURRENT_BINARY_DIR}/web/${name}")
endfunction()
add_player(export_player main.c)
add_player(export_player_cpp main.cpp)
