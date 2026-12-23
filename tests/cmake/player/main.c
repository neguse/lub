// The player of a game with C and C++ of its own (tests/vm/extension/game).
#include <lub/lub_player.h>

LUB_EXTERNALS(Ext);

// The C of a game of `tcs c` calls the functions by their names, also those
// that are written in C++.
void Cpp_Sum(TcsHeap *heap, void *into, void *const *arguments,
             const TcsSignature *types);
void Cpp_Upper(TcsHeap *heap, void *into, void *const *arguments,
               const TcsSignature *types);
static const TcsExternal by_name[] = {{"Cpp_Sum", Cpp_Sum},
                                      {"Cpp_Upper", Cpp_Upper}};
static const int32_t by_name_count = 2;

static const LubExternals externals[] = {
    {Ext_externals, &Ext_externals_count},
    {by_name, &by_name_count},
};
static const LubPlayer player = {externals, 2, NULL, NULL};

LUB_PLAYER_MAIN(&player)
