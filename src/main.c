// lub: the player, and with LUB_EDITOR the one that has lider in it.
#include <lub/lub_player.h>

#ifdef LUB_EDITOR
extern const unsigned char lub_lider_pack[];
extern const size_t lub_lider_pack_size;
LUB_EXTERNALS(Jamo); // the Japanese input of lider (src/jamo_extension.c)
LUB_EXTERNALS(Tcs);  // the compiler, as lider uses it (src/tcs_extension.c)
static const LubExternals externals[] = {
    {Jamo_externals, &Jamo_externals_count},
    {Tcs_externals, &Tcs_externals_count}};
static const LubPlayer player = {externals, 2, lub_lider_pack,
                                 &lub_lider_pack_size};
#else
static const LubPlayer player = {NULL, 0, NULL, NULL};
#endif

LUB_PLAYER_MAIN(&player)
