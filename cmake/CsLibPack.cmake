# Packs cs-lib into a zip of stored entries and writes it as a C array: the pack lub serves cs-lib/ from (src/files.h).
# Stored entries keep the reader small, and any zip tool lists the pack.
# Run in cs-lib, so that the entries are named from it (lub/Math.cs):
#   cmake -DZIP=<cs-lib.zip> -DOUT=<cs_lib_pack.c> -P CsLibPack.cmake
file(GLOB_RECURSE files RELATIVE "${CMAKE_CURRENT_SOURCE_DIR}" "*.cs")
list(SORT files)
file(REMOVE "${ZIP}")
file(ARCHIVE_CREATE OUTPUT "${ZIP}" PATHS ${files} FORMAT zip COMPRESSION None)
file(READ "${ZIP}" hex HEX)
string(LENGTH "${hex}" hex_length)
math(EXPR length "${hex_length} / 2")
string(REGEX REPLACE "([0-9a-f][0-9a-f])" "0x\\1," bytes "${hex}")
file(WRITE "${OUT}" "/* cs-lib as a zip of stored entries, made by cmake/CsLibPack.cmake. Do not edit by hand. */\n#include <stddef.h>\n\nconst unsigned char lub_cs_lib_pack[] = {${bytes}0};\nconst size_t lub_cs_lib_pack_size = ${length};\n")
