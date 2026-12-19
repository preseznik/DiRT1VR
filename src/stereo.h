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
// Photo Mode's start from a view in the car (cockpit, dashboard, bonnet, bumper): true with a
// chase camera's place behind and above the player's car and its look towards the car; false when
// the camera (world: rows right, up, back, position) is outside the car or the car is unknown.
// It also shows the car's chase view (its body drawn); ChaseEnd puts the race's view back.
bool ChaseStart(const float (&world)[16], float (&position)[3], float (&forward)[3]) noexcept;
void ChaseEnd() noexcept;

} // namespace dirt1vr::stereo
