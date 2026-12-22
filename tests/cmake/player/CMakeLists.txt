# Check that a project outside lub can build its own player with find_package(lub), with C of its own for the game linked in.
# cmake -S tests/cmake/player -B <out> -Dlub_DIR=<lub build directory>
# <out>/export_player tests/vm/extension/game/Game.csproj
cmake_minimum_required(VERSION 3.22)
project(lub_export_player C CXX)
find_package(lub REQUIRED CONFIG)
add_executable(export_player main.c ../../vm/extension/game/ext.c)
target_compile_definitions(export_player PRIVATE LUB_EXTENSION_LINKED)
target_link_libraries(export_player PRIVATE lub::lub_vm_player)
lub_vm_player_link_options(export_player "${CMAKE_CURRENT_BINARY_DIR}/web")
