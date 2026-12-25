#pragma once
#include <lub/lub_api.h>
#include <stdbool.h>

bool lubwebxr_active(void);
bool lubwebxr_focused(void);
// The pixels of the picture of an eye. false without a session, and until the
// headset has told them
bool lubwebxr_size(int *width, int *height);
bool lubwebxr_view(int eye, float near_plane, float far_plane, LubXrView *out);
bool lubwebxr_input(int hand, LubXrInput *out);
void lubwebxr_begin(void);
void lubwebxr_present(bool rendered);
