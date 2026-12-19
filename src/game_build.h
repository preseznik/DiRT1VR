#pragma once
#include <cstdint>

// Builds of DiRT.exe the mod knows. Every game address the mod uses is listed per build, each code
// address with the bytes that must be found there before anything is hooked or called. An unknown
// build runs unmodified; on a known build, a feature whose addresses are not known for it (zero) or
// whose bytes differ stays off.
namespace dirt1vr::build {

enum Id : int {
    // Colin McRae: DiRT 1.2.0.0 as patch 1.22 leaves it, without StarForce (FileVersion 1.2.0.0, linked 2007-08-08;
    // patch 1.21 gives the same version wrapped in StarForce, which this build table does not know). 8,573,440 bytes,
    // not packed, ImageBase 0x400000 without the dynamic-base flag (it loads at its preferred base),
    // not large address aware.
    Retail121,
    Count
};

struct KnownBuild {
    const char* sha256;
    const char* name;
    const char* laaSha256; // the same file with the Large Address Aware header bit set (the launcher's option)
};

inline constexpr KnownBuild kKnownBuilds[Count] = {
    {"e10268f8233b90a9c162e097ffa81b272d49824487ec80ca6d0ba6fd3cb4e3c3", "1.2.0.0 (patch 1.22)",
     "e4b66bd39e1a516674e885af7d459751bf87bd85e4f69c17e4ab65f67755aaed"},
};

// Game data that later modules read. Zero: not known yet for the build (what reads it stays off).
// Not filled yet: stereo.cpp keeps its own sites. Confirmed at runtime (probe, xr-sim) for Retail121:
//   View::RenderWithCamera(camera, context, node) at 0x44A290, called from View::Draw 0x44AEB0
//   (main view vtable 0xAAA418), which stereo.cpp runs once per eye.
//   Camera node (vtable 0xB11950): world 4x4 +0x80, fov +0xE4, near/far +0xE8/+0xEC, aspect +0xF0,
//   projection +0x110, view +0x150, view-projection +0x190. Main camera = [CameraPlugin + 0x54].
// The engine is Codemasters' Neon (DiRT 1), not EGO; none of the DiRT 2/3 or GRID addresses apply.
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
