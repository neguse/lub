// The part of the host API (include/lub/lub_host.h) implementation shared with
// the player.
#pragma once
#include "app.h"
#include "lub/lub_host.h"
#include <SDL3/SDL.h>
#include <stdbool.h>

// Turn an SDL event into LubEventData for OnEvent; an input event is folded
// into App.input on the way (lub_host_input). true if written to out (false
// for ignored events). quit is returned with kind = LUB_EVENT_KIND_QUIT and
// also sets quit_requested.
bool lub_host_translate_event(App *app, const SDL_Event *e, LubEventData *out);

// Fold an input event into App.input and write the LubEventData that OnEvent
// receives for it. The input of the OS and of --control both come through here.
void lub_host_input(App *app, const InputEvent *e, LubEventData *out);

// Scale from window coordinates (SDL mouse) to framebuffer pixels.
// 1 except for high pixel density windows (metal backend).
float lub_host_pixel_density(Process *proc);

// Rectangle of the main target (framebuffer pixels).
// On devices with a notch or home indicator it is the safe area, and the origin
// for game drawing and input is its top-left corner. Otherwise it is the whole
// window (x = y = 0). A fixed size (Process.fixed_w) replaces the window, and
// without a window it is Width / Height from App.Config.
void lub_host_main_rect(Process *proc, int *x, int *y, int *w, int *h);
