#pragma once
#include "common.h"

// Per-eye stereo for the 3D scene: View::Draw runs once per eye with the eye's camera (see the
// notes in stereo.cpp), in the car; outside it the game shows on the flat virtual screen.
namespace dirt1vr::stereo {

void Install() noexcept; // at game code ready
void OnReset() noexcept; // before IDirect3DDevice9::Reset
// Before IDirect3DDevice9::Present: the game window (desktop mirror) gets the left eye, both eyes
// or the game's picture, made opaque.
void BeforePresent(IDirect3DDevice9* device) noexcept;
// The player car's id in a race (its folder under cars\, e.g. "sil"), else "".
void PlayerCar(char (&id)[16]) noexcept;
// The last frame's two eye passes on the render thread, in milliseconds (0 outside the cockpit view).
double EyePassMs() noexcept;
// Why this session has no 3D (null when the eye passes are in place): for the VR key's log line.
const char* Unavailable() noexcept;
// In an eye pass, on its thread: the eye's field of view as half-widths and centre offsets of its
// tangents (sx = (r - l) / 2, ox = (r + l) / 2; y alike). False outside the eye passes.
bool EyeFrustum(float& sx, float& sy, float& ox, float& oy) noexcept;

} // namespace dirt1vr::stereo
