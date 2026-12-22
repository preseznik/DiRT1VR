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
// In a race (the main view), stereo.cpp draws the scene once per eye with head tracking.

namespace dirt1vr {

struct Config {
    bool active{};            // DIRT1VR_ACTIVE=1: the proxy does anything at all
    bool on12{};              // DIRT1VR_D3D9ON12=1: create the D3D9 object through Direct3DCreate9On12
    bool vr{};                // DIRT1VR_VR=1: OpenXR output; implies on12
    bool stereo{true};        // DIRT1VR_STEREO=0: VR shows the flat virtual screen even in the car
    // DIRT1VR_STEREO_OUTSIDE=1: also per eye when the race camera is outside the car (chase,
    // flybys, replays); by default those are on the flat virtual screen.
    bool stereoOutside{};
    bool steadyCockpit{true}; // DIRT1VR_STEADY_COCKPIT=0: the game's head and body movement in the cockpit stays
    bool cockpitStart{true};  // DIRT1VR_COCKPIT_START=0: races start in the game's saved view, not the cockpit view
    char startView[24]{"head-cam"}; // DIRT1VR_START_VIEW: which cockpit view races start in (dashboard or head-cam)
    // DIRT1VR_SHADOWS: 1 (default) fits the sun's shadow maps once per frame to the game's own
    // camera, widened to both eyes' field of view, so they hold still when the head moves;
    // 0 lets each eye fit them to its head-tracked view (0.1.1 behaviour).
    unsigned shadows{1};
    bool shadowsOnce{true};   // DIRT1VR_SHADOWS_ONCE=0: each eye draws the shadow maps again
    bool fpsDisplay{};        // DIRT1VR_FPS=1: frame rate display in the headset from the start (Ctrl+F toggles it)
    // DIRT1VR_CAR_LOD: 1 (default) picks the cars' level of detail by distance alone in VR; 0 keeps
    // the game's choice, which drops cars outside its own (forward) view to the lowest detail.
    unsigned carLod{1};
    // DIRT1VR_CULL_HEAD: 1 (default) the scene's trackside objects (buildings, trees, tyre walls,
    // crowds) are chosen for where the head looks in VR, not the game's forward view; 0 the game's.
    bool cullHead{true};
    // DIRT1VR_HIDE_DRIVER / DIRT1VR_HIDE_CODRIVER=1: the player's driver (your own body) or co-driver
    // is not drawn while the race is in stereo (stereo.cpp).
    bool hideDriver{}, hideCodriver{};
    // DIRT1VR_NEAR_CM (1..9): the car interior's near plane in VR (DiRT's own: 9.5 cm); 0 the game's.
    unsigned nearCm{};
    bool probe{};             // DIRT1VR_PROBE=1: log the game's scene-render calls and cameras (scene_probe.cpp)
    unsigned eyePercent{100}; // DIRT1VR_EYE_PERCENT (50..150): eye images at this share of the runtime's size
    unsigned fovPercent{100}; // DIRT1VR_FOV_PERCENT (70..100): field of view drawn, as a share of each view's tangents
    unsigned recenterKey{};   // DIRT1VR_RECENTER_KEY: virtual-key code that recentres (default VK_DELETE, 0 none)
    unsigned recenterMods{1}; // DIRT1VR_RECENTER_MODS: modifiers held with it, exactly: Ctrl 1, Alt 2, Shift 4
    unsigned vrKey{};         // DIRT1VR_VR_KEY: virtual-key code that switches the race between 3D and the flat screen (default F9, 0 none)
    unsigned vrMods{};        // DIRT1VR_VR_MODS: modifiers held with it, exactly (as the recentre's)
    unsigned fpsKey{};        // DIRT1VR_FPS_KEY: virtual-key code of the frame rate display (default 'F', 0 none)
    unsigned fpsMods{1};      // DIRT1VR_FPS_MODS: its modifiers (default Ctrl)
    unsigned shotKey{};       // DIRT1VR_SHOT_KEY: virtual-key code of the 3D screenshot (default F12, 0 none)
    unsigned shotMods{1};     // DIRT1VR_SHOT_MODS: its modifiers (default Ctrl)
    unsigned shotAfter{};     // DIRT1VR_SHOT_AFTER: a screenshot at this cockpit frame (tests)
    wchar_t recenterDevice[64]{}; // DIRT1VR_RECENTER_BUTTON="<device name>|<button 1..32>": a pad or wheel button recentres too
    unsigned recenterButton{};
    wchar_t vrDevice[64]{};       // DIRT1VR_VR_BUTTON="<device name>|<button 1..32>": switches the race between 3D and flat, as the VR key
    unsigned vrButton{};
    bool levelHorizon{true};
    bool noBloom{};           // DIRT1VR_NO_BLOOM=1: VR without the game's bloom (post_blur.cpp)
    bool noPostBlur{};        // DIRT1VR_NO_POST_BLUR=1: VR without the game's depth of field and motion blur (post_blur.cpp)
    unsigned mirror{1};
    bool windowPresent{true}; // DIRT1VR_WINDOW_PRESENT=0: the game's own Present to its window (black on D3D9On12)       // DIRT1VR_MIRROR: the game window in 3D shows 0 the last eye drawn (right), 1 the left eye, 2 both  // DIRT1VR_LEVEL_HORIZON=0: recentring also takes the head's pitch and roll
    unsigned panelKey{VK_TAB}; // DIRT1VR_PANEL_KEY: virtual-key code that opens the settings panel (0 none)
    unsigned panelPad{0x0020}; // DIRT1VR_PANEL_PAD: Xbox controller button(s) (XINPUT_GAMEPAD_* mask) that open it (0 none; Back)
    float screenDistance{2.2f}, screenWidth{2.8f}; // DIRT1VR_SCREEN_CM=distance,width[,height[,curve %]] (virtual screen, centimetres)
    float screenHeight{}, screenCurve{}; // height above eye level (m); curve 0 flat .. 1 (centred on you)
    bool screenFollow{};      // DIRT1VR_SCREEN_FOLLOW: the menu screen turns after you when you look well away from it
    // DIRT1VR_HUD_CM=distance,width,drop: the race HUD's panel in the cockpit, ahead of the recentred
    // eyepoint (drop: how far below eye level its centre is). hudDrop here is the height of its
    // centre (negative: below eye level). The settings panel changes all three live.
    float hudDistance{2.0f}, hudWidth{2.0f}, hudDrop{-0.10f};
    bool hudFollow{};         // DIRT1VR_HUD_FOLLOW=1: the race HUD follows your view (else fixed in the cockpit)
    bool fpsFixed{true};      // DIRT1VR_FPS_FIXED=0: the frame rate display follows your view (else fixed in place)
    char hudHide[160]{};      // DIRT1VR_HUD_HIDE: the race HUD's parts left out (osd_parts.cpp), comma separated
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
IDirect3DDevice9* ObservedDevice() noexcept;                       // the game's device, once created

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
