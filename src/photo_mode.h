#pragma once
#include "common.h"
#include <xinput.h>

// Photo Mode (after DiRT2VR's): in a race that stands still (the pause menu, also the start and
// results screens), P on the keyboard or a click of the controller's right stick puts a free camera
// in place of the game's. The race stays frozen; the pause menu and the race HUD are hidden.
//   Move              W A S D, rise / descend E / Q      left stick, right / left trigger
//   Look              mouse                              right stick
//   Faster / slower   Shift / Ctrl                       right / left bumper
//   Zoom (monitor)    Page Up / Page Down                D-pad up / down (panel hidden)
//   Tilt (monitor)    Z / C (the keys beside X)          D-pad left / right (panel hidden)
//   Clear zoom, tilt  middle mouse button                right-stick click
//   Starting view     R                                  Y
//   Save a photo      P                                  A
//   Photo panel       Up / Down choose, Left / Right change; H hides it   D-pad; View hides it
//   Back to the menu  Esc                                B or Start
// In VR the headset looks around the free camera (stereo.cpp draws it per eye); turning is smooth,
// movement follows where you look, and there is no zoom, tilt or pitch from the controls (the
// headset sets the view). A photo is both eyes side by side (screenshot.cpp), on the monitor the
// game's picture; the panel is never in it. The game sees none of the keys, buttons and devices
// while Photo Mode is on (input_filter.cpp), nor the ones held when it ends until they are let go.
// DIRT1VR_PHOTO_MODE=0 turns it off.
namespace dirt1vr::photo {

bool Requested() noexcept;
// The pause menu's Photo Mode row was chosen (pause_photo.cpp): it starts at the next frame drawn.
void EnterFromMenu() noexcept;
// Photo Mode or DLSS 5 while driving (neural.cpp): the monitor's camera and HUD hooks are wanted.
bool Hooks() noexcept;
// At game code ready (after the race clock): logs the controls.
void Install() noexcept;

// Render thread, each frame the race is drawn (stereo.cpp), before it is: polls the keys, enters
// and leaves Photo Mode. While it is on, world (the game camera's, rows, metres) and fov (vertical,
// degrees) become the free camera's and it returns true. headPose: in VR the left eye's pose
// relative to the camera (rows), for "where you look"; null on the monitor.
bool Frame(float (&world)[16], float& fov, const float* headPose) noexcept;
bool Active() noexcept;

// The game's input while Photo Mode is on and until the keys held at its end are let go.
bool BlocksDik(unsigned dik) noexcept;
// Controller: false when the game may read it as it is; true: it gets a neutral controller.
bool BlocksPad() noexcept;
// The controller buttons kept from the game (the DLSS 5 driving panel's D-pad while it is open).
WORD BlockedPadButtons() noexcept;
// Other DirectInput devices (mouse, wheels): they hold still for the game while Photo Mode is on.
bool FreezesDevices() noexcept;
// The mod's own mouse reads pass the filters (photo_mode.cpp's mouse look).
bool OwnRead() noexcept;

// VR: a photo is wanted (vr_screen.cpp takes it from the next eye images); consumes the request.
bool TakeVrShot() noexcept;
// Monitor, before Present: saves a photo when asked, then draws the panel onto the picture.
// Also DLSS 5 in Photo Mode (N) and the DLSS 5 driving panel (F8).
void BeforePresent(IDirect3DDevice9* device) noexcept;
// Monitor, the race HUD is about to be drawn: DLSS 5 while driving processes the scene first.
void BeforeHud(IDirect3DDevice9* device) noexcept;
void OnReset() noexcept;

// The panel (VR: a quad layer while Photo Mode is on and the panel shown).
constexpr unsigned kWidth = 640, kHeight = 860;
bool PanelShown() noexcept;
unsigned Version() noexcept;
bool Paint(BYTE* pixels) noexcept; // kWidth x kHeight premultiplied BGRA

} // namespace dirt1vr::photo
