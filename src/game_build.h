#pragma once
#include <cstdint>

// Builds of DiRT.exe the mod knows. Every game address the mod uses is listed per build, each code
// address with the bytes that must be found there before anything is hooked or called. An unknown
// build runs unmodified; on a known build, a feature whose addresses are not known for it (zero) or
// whose bytes differ stays off.
namespace dirt1vr::build {

enum Id : int {
    // Colin McRae: DiRT, patch 1.21 (FileVersion 1.2.0.0, linked 2007-08-08). 8,573,440 bytes,
    // not packed, ImageBase 0x400000 without the dynamic-base flag (it loads at its preferred base),
    // not large address aware.
    Retail121,
    Count
};

struct KnownBuild {
    const char* sha256;
    const char* name;
};

inline constexpr KnownBuild kKnownBuilds[Count] = {
    {"e10268f8233b90a9c162e097ffa81b272d49824487ec80ca6d0ba6fd3cb4e3c3", "1.2.0.0 (patch 1.21)"},
};

// Game data that later modules read. Zero: not known yet for the build (what reads it stays off).
// The EGO 1.0 scene-render call, the camera record and the race state are still to be found.
struct Globals {
    uintptr_t sceneRender; // the call that draws the 3D scene once (per-eye stereo is built on it)
    uintptr_t camera;      // the active camera record
};
inline constexpr Globals kGlobals[Count] = {
    {.sceneRender = 0, .camera = 0},
};

// A code address and the bytes expected there: hex pairs, spaces between them ignored, "??" any byte.
struct Site {
    uintptr_t at;
    const char* bytes;
};

// The game's bytes at site.at match (false for an unknown site, at 0, or one outside the image).
bool Matches(const Site& site) noexcept;
// The same check for several sites; logs the first that differs, with `what`.
bool MatchesAll(const char* what, const Site* sites, unsigned count) noexcept;
template <unsigned N> bool MatchesAll(const char* what, const Site (&sites)[N]) noexcept {
    return MatchesAll(what, sites, N);
}

} // namespace dirt1vr::build
