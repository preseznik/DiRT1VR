#pragma once
// The frame rate display in the headset (Ctrl+F, or DIRT1VR_FPS=1 / the launcher from the start):
// frames per second and frame times, painted on the CPU into a small head-fixed quad (vr_screen.cpp).
#include <windows.h>

namespace dirt1vr::perf {

constexpr unsigned kWidth = 512, kHeight = 168;

struct Stats {
    double frameMs{};   // between frames (xrWaitFrame to xrWaitFrame), averaged
    double worstMs{};   // the longest of them
    double workMs{};    // from xrWaitFrame to the frame's submission: the game's and the mod's work
    double eyePassMs{}; // both eyes' scene passes in the cockpit (the render thread's time)
    bool cockpit{};     // the frame was in stereo (in the cockpit)
    unsigned version{};
};

// Paints the display into pixels (kWidth x kHeight, 32-bit premultiplied BGRA).
bool Paint(BYTE* pixels, const Stats& stats) noexcept;

} // namespace dirt1vr::perf
