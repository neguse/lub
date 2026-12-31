/* The C of lider's Tcs (lider/src/Tcs.ref.cs): what the editor asks of the tcs
 * in lub (compiler.h). lub links it into the players that carry lider
 * (lub_editor in CMakeLists.txt). */
#include "compiler.h"
#include <SDL3/SDL_log.h>
#include <lub/lub_extension.h>

LUB_NATIVE(Tcs_Format) {
  (void)types;
  static Compiler *formatter; /* beside the one that holds the game */
  TcsString *text = *(TcsString **)arguments[0];
  SourceText file = {"", text->bytes, (size_t)text->count,
                     *(bool *)arguments[1]};
  if (!formatter)
    formatter = compiler_new(NULL);
  Build made = compiler_format(formatter, &file);
  /* A mistake of the writer has a line. Without one it is a bug of tcs */
  if (made.error_count > 0 && made.errors[0].line == 0)
    SDL_Log("%s", made.errors[0].text);
  *(TcsString **)into = made.bytes ? tcs_string(heap, (const char *)made.bytes,
                                                (int32_t)made.size)
                                   : text;
}

LUB_EXTENSION(Tcs, LUB_FUNCTION(Tcs_Format))
