#pragma once
// The lines that lub writes for the person who runs it: log_error when
// something could not be done, SDL_Log for anything else. On the web only the
// first is an error in the console of the browser, so that one who looks for
// errors there finds none while a game runs well.
#include <SDL3/SDL_log.h>

#define log_error(...) SDL_LogError(SDL_LOG_CATEGORY_APPLICATION, __VA_ARGS__)

// Call it where lub starts, before the first line.
void log_start(void);
