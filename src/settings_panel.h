#pragma once
#include "common.h"

// The in-game VR settings panel (after rFactor1VR's Seat & HUD panel). In VR, the panel key
// (DIRT1VR_PANEL_KEY, Tab) shows a panel in front of you, in a race or in the menus:
//   Up / Down      choose a setting          Left / Right   change it (hold to go faster)
//   Backspace      back to its default       Enter or Tab   save and close
//   Esc            put everything back and close
// The settings: the seat (sideways, height, forward), the race HUD (distance, width, height) and
// the menu screen (distance, width). They change live. Saving writes %LOCALAPPDATA%\DiRT1VR\panel.txt
// (HUD and screen; the launcher reads it back) and seats.txt (vr_screen.cpp: one seat per car).
// While the panel is open the game does not see the keys it uses (input_filter.cpp), nor ever the
// panel key itself.
namespace dirt1vr::panel {

// Metres. The seat is in the recentred head frame (OpenXR axes: +X right, +Y up, +Z back);
// hudHeight is the HUD centre's height relative to the eyes (negative: below).
struct Values {
    float seatX, seatY, seatZ;
    float hudDistance, hudWidth, hudHeight;
    float screenDistance, screenWidth, screenHeight, screenCurve;
};

enum class Event { None, Opened, Changed, Saved, Cancelled };

// Game thread, once per XR frame: reads the keys while the game window has the focus and edits
// values live (Cancelled: values are back to what they were when the panel opened).
Event Poll(Values& values) noexcept;
bool IsOpen() noexcept;

// The panel's picture: kWidth x kHeight premultiplied BGRA, which changes when Version does.
constexpr unsigned kWidth = 768, kHeight = 1024;
unsigned Version() noexcept;
bool Paint(BYTE* pixels) noexcept;

// The car the seat rows belong to ("" or null: the universal seat), shown in the Seat heading.
void SetSeatCar(const char* car) noexcept;

// Input thread: whether the game must not see this DirectInput key now.
bool BlocksDik(unsigned dik) noexcept;

} // namespace dirt1vr::panel
