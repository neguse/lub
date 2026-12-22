// The player of a game with C of its own (tests/vm/extension/game).
#include <lub/lub_player.h>

LUB_EXTERNALS(Ext);
static const LubExternals externals[] = {{Ext_externals, &Ext_externals_count}};
static const LubPlayer player = {.externals = externals, .count = 1};

LUB_PLAYER_MAIN(&player)
