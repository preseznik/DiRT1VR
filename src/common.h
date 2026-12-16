#pragma once
#include <windows.h>
#include <d3d9.h>
#include <cstdint>
#include "game_build.h"

// Shared declarations for the DiRT1VR d3d9.dll proxy.
//
// The proxy changes nothing in the game unless DIRT1VR_ACTIVE=1 (the launcher sets it). With it, it
// logs, and with DIRT1VR_VR=1 it creates the game's Direct3D 9 through D3D9On12 on the OpenXR
// adapter and shows the back buffer in the headset on a flat virtual screen (vr_screen.cpp).
// Per-eye stereo (stereo.cpp) needs the game's scene-render call and camera, not known yet.

namespace dirt1vr {

struct Config {
    bool active{};            // DIRT1VR_ACTIVE=1: the proxy does anything at all
    bool on12{};              // DIRT1VR_D3D9ON12=1: create the D3D9 object through Direct3DCreate9On12
    bool vr{};                // DIRT1VR_VR=1: OpenXR output; implies on12
    unsigned eyePercent{100}; // DIRT1VR_EYE_PERCENT (50..150): eye images at this share of the runtime's size
    unsigned recenterKey{};   // DIRT1VR_RECENTER_KEY: virtual-key code that recentres (default VK_DELETE, 0 none)
    unsigned recenterMods{1}; // DIRT1VR_RECENTER_MODS: modifiers held with it, exactly: Ctrl 1, Alt 2, Shift 4
    float screenDistance{2.2f}, screenWidth{2.8f}; // DIRT1VR_SCREEN_CM=distance,width (virtual screen, centimetres)
    wchar_t logDir[MAX_PATH]{}; // DIRT1VR_LOG_DIR, else %LOCALAPPDATA%\DiRT1VR\logs\proxy-<time>
};
const Config& GetConfig() noexcept;

void Log(const char* format, ...) noexcept;
void LogFlush() noexcept;

// The process this DLL was loaded into.
struct Host {
    bool isGame{};          // main module is named DiRT.exe
    bool supported{};       // its SHA-256 is a build listed in game_build.h
    int build = -1;         // which one (build::Id), -1 none
    char sha256[65]{};
    uintptr_t imageBase{}, imageEnd{};
    uintptr_t textBegin{}, textEnd{};
    wchar_t path[MAX_PATH]{};
};
const Host& GetHost() noexcept;
// The running build's entry of a per-build table (null when the build is unknown or not the game).
template <class T> const T* ForBuild(const T (&table)[build::Count]) noexcept {
    const Host& host = GetHost();
    return host.supported ? &table[host.build] : nullptr;
}

IDirect3D9* ObserveDirect3D(IDirect3D9* d3d, bool on12) noexcept; // device_hooks.cpp

struct Counters {
    volatile LONG direct3dCreates;
    volatile LONG deviceCreates;
    volatile LONG presents;
    volatile LONG resets;
    volatile LONG on12Active;
};
Counters& GetCounters() noexcept;

} // namespace dirt1vr

// Versioned status for local diagnostics (exported as DIRT1VRGetStatus).
struct DIRT1VRStatus {
    uint32_t size = sizeof(DIRT1VRStatus);
    uint32_t version = 1;
    uint32_t active{};
    uint32_t supportedHost{};
    uint32_t on12{};
    uint32_t direct3dCreates{};
    uint32_t deviceCreates{};
    uint32_t presents{};
    uint32_t resets{};
};
