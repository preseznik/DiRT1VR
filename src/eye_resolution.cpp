#include "common.h"
#include "vr_screen.h"

// In stereo VR the game renders at the headset's eye size, whatever resolution its settings hold.
//
// The start-up settings reader (0x43E5B0 region) reads graphics_card/resolution width and height
// from hardware_settings_config.xml through XmlNode::ReadInt (0x72DEB0, thiscall(name, int* out),
// ret 8). Its two calls are pointed at the functions below, which read the stored value and then
// give the eye size instead. The eye size is offered to the game as a display mode
// (device_hooks.cpp), so the game's own checks accept it. The launcher puts the user's resolution
// back in the file after the session, in case the game saves the eye size.
//
// The game draws for the display shape its aspect setting names ("16:9"): it passes the settings
// to DisplaySettings::Set (0x8D7050, thiscall(width, height, pixel aspect), ret 0xC) with pixel
// aspect = (16/9) / (width/height). At the eye size the pixels are wide, so the flat screen and the
// HUD panel are shown at that display shape (vr::SetDisplayAspect), not the image's.
namespace dirt1vr::eye_resolution {
namespace {

constexpr build::Site kReadWidth[build::Count] = {{0x43E65F, "e8 4c f8 2e 00 8d 4c 24 38"}};
constexpr build::Site kReadHeight[build::Count] = {{0x43E699, "e8 12 f8 2e 00 8d 4c 24 38"}};
// graphics_card/resolution fullscreen, read through XmlNode::ReadBool (0x72DE30, thiscall(name, bool* out), ret 8).
constexpr build::Site kReadFullscreen[build::Count] = {{0x43E625, "e8 06 f8 2e 00 8d 4c 24 38"}};
constexpr uintptr_t kReadBool = 0x72DE30;
constexpr uintptr_t kReadInt = 0x72DEB0;
constexpr build::Site kSetDisplay[build::Count] = {{0x43E824, "e8 27 88 49 00 8b 44 24 24"}};
constexpr uintptr_t kSetDisplayTarget = 0x8D7050;

using ReadIntFn = bool(__fastcall*)(void* node, void* edx, const char* name, int* out);
using ReadBoolFn = bool(__fastcall*)(void* node, void* edx, const char* name, bool* out);

bool Override(int* out, bool width) {
    UINT eyeWidth = 0, eyeHeight = 0;
    if(!out || !vr::EyeSize(eyeWidth, eyeHeight)) {
        Log("eye resolution: the eye size is not known yet; the game keeps its resolution setting");
        return false;
    }
    const int stored = *out;
    *out = int(width ? eyeWidth : eyeHeight);
    Log("eye resolution: %s %d in the settings, %d used (the headset's eye size)", width ? "width" : "height", stored, *out);
    return true;
}

bool __fastcall ReadWidth(void* node, void*, const char* name, int* out) {
    const bool read = reinterpret_cast<ReadIntFn>(kReadInt)(node, nullptr, name, out);
    return Override(out, true) || read;
}

bool __fastcall ReadHeight(void* node, void*, const char* name, int* out) {
    const bool read = reinterpret_cast<ReadIntFn>(kReadInt)(node, nullptr, name, out);
    return Override(out, false) || read;
}

// Fullscreen in VR: the game looks for a fullscreen mode at the eye size and, finding none it can use,
// goes on without a device and crashes (0x442B22) before the menus. That is the setting a first start
// writes (fullscreen="true" at 800x600), so in VR the game always runs in a window (the monitor shows
// the mirror either way).
bool __fastcall ReadFullscreen(void* node, void*, const char* name, bool* out) {
    const bool read = reinterpret_cast<ReadBoolFn>(kReadBool)(node, nullptr, name, out);
    if(out && *out) {
        *out = false;
        Log("eye resolution: fullscreen in the settings, a window used in VR");
    }
    return read;
}

using SetDisplayFn = void(__fastcall*)(void* settings, void* edx, int width, int height, float pixelAspect);

// Aspect "normal" (the game's default, before its options were ever saved) keeps square pixels, so
// the game lays out its menus and HUD for the eye image's own shape (about 1:1), narrower than the
// 4:3 they are made for: the pause menu was cut off at both sides. In VR the game then draws for a
// 16:9 display, as with the aspect setting the game's options write.
void __fastcall SetDisplay(void* settings, void*, int width, int height, float pixelAspect) {
    if(width > 0 && height > 0 && pixelAspect > 0.1f && pixelAspect < 10 && pixelAspect * float(width) / float(height) < 1.3f) {
        const float wide = (16.0f / 9.0f) / (float(width) / float(height));
        Log("eye resolution: the aspect setting gives a %.3f display, narrower than the game's menus: a 16:9 display used",
            pixelAspect * float(width) / float(height));
        pixelAspect = wide;
    }
    reinterpret_cast<SetDisplayFn>(kSetDisplayTarget)(settings, nullptr, width, height, pixelAspect);
    if(width > 0 && height > 0 && pixelAspect > 0.1f && pixelAspect < 10) {
        const float aspect = pixelAspect * float(width) / float(height);
        vr::SetDisplayAspect(aspect);
        Log("eye resolution: the game draws for a %.3f display (%dx%d, pixel aspect %.3f)", aspect, width, height, pixelAspect);
    }
}

bool PointCall(const build::Site& site, void* target) {
    auto call = reinterpret_cast<uint8_t*>(site.at);
    DWORD old = 0;
    if(!VirtualProtect(call, 5, PAGE_EXECUTE_READWRITE, &old)) return false;
    const auto relative = int32_t(reinterpret_cast<uintptr_t>(target) - (site.at + 5));
    memcpy(call + 1, &relative, sizeof relative);
    VirtualProtect(call, 5, old, &old);
    FlushInstructionCache(GetCurrentProcess(), call, 5);
    return true;
}

} // namespace

void Install() noexcept {
    const Config& config = GetConfig();
    if(!config.vr) return;
    if(const build::Site* display = ForBuild(kSetDisplay); display && build::Matches(*display))
        PointCall(*display, reinterpret_cast<void*>(&SetDisplay));
    else
        Log("eye resolution: display settings call not as expected; screens use the image shape");
    if(!config.stereo || config.probe) return;
    const build::Site* width = ForBuild(kReadWidth);
    const build::Site* height = ForBuild(kReadHeight);
    if(!width || !height || !build::Matches(*width) || !build::Matches(*height)) {
        Log("eye resolution: the settings reader is not as expected; the game keeps its resolution setting");
        return;
    }
    const bool ok = PointCall(*width, reinterpret_cast<void*>(&ReadWidth)) && PointCall(*height, reinterpret_cast<void*>(&ReadHeight));
    Log("eye resolution: settings reader %s", ok ? "redirected" : "could not be changed");
    if(const build::Site* fullscreen = ForBuild(kReadFullscreen); fullscreen && build::Matches(*fullscreen))
        Log("eye resolution: fullscreen setting %s", PointCall(*fullscreen, reinterpret_cast<void*>(&ReadFullscreen)) ? "read as windowed" : "could not be changed");
    else
        Log("eye resolution: the fullscreen read is not as expected; a fullscreen setting may stop VR");
}

} // namespace dirt1vr::eye_resolution
