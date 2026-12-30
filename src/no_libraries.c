// In place of the packs of the libraries (src/files.h), for the players that do
// not compile C#: they would only carry its sources around. cs-lib/... is no
// mount there, so it is in the directory of the game, where `lub export` puts
// what the game read of it.
#include "files.h"

const unsigned char lub_cs_lib_pack[1] = {0}, lub_tcs_system_pack[1] = {0};
const size_t lub_cs_lib_pack_size = 0, lub_tcs_system_pack_size = 0;
