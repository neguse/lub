// The same player as main.c, written in C++.
#include <lub/lub_player.h>

LUB_EXTERNALS(Ext);
LUB_EXTERNALS(Cpp);
static const LubExternals externals[] = {
    {Ext_externals, &Ext_externals_count},
    {Cpp_externals, &Cpp_externals_count},
};
static const LubPlayer player = {externals, 2, NULL, NULL};

LUB_PLAYER_MAIN(&player)
