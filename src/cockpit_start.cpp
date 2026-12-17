#include "common.h"
#include <MinHook.h>
#include <intrin.h>
#include <cstring>

// Races start in the cockpit (helmet) view in VR (DIRT1VR_COCKPIT_START, on by default).
//
// A car's views (cars/<id>/cameras.xml: chase_close, chase_far, bumper, bonnet, dashboard,
// head-cam, the replay views) live in its ViewManager (car +0x598). ViewManager::FindView
// (0x6B7E60, thiscall(name), ret 4) gives a view's index by its ident, and SetView (0x6C0E50) shows
// it. When a race starts, the game looks up its saved "current_camera" setting with FindView
// (0x51DA17 in 0x51D9C0, and 0x4EF44F) and shows that view. Only those lookups are answered with
// head-cam (when the car has one); camera cycling, replays and the crash cameras look views up
// unchanged, and the game's setting is not touched: the player's own choice of view in the race is
// still remembered by the game as before.
namespace dirt1vr::cockpit_start {
namespace {

constexpr build::Site kFindView[build::Count] = {{0x6B7E60, "83 7c 24 04 00 53 55 56 57 8b e9"}};
// Return addresses of the race-start lookups of the saved camera.
constexpr uintptr_t kStartLookups[] = {0x51DA1C, 0x4EF454};

using FindViewFn = int(__fastcall*)(void* manager, void* edx, const char* name);
FindViewFn realFindView{};
unsigned logged = 0;

int __fastcall HookFindView(void* manager, void*, const char* name) {
    const uintptr_t caller = reinterpret_cast<uintptr_t>(_ReturnAddress());
    static unsigned lookups = 0;
    if(lookups++ < 24) { // which lookups a session makes, for the log
        char text[40]{};
        __try {
            if(name) strncpy_s(text, name, _TRUNCATE);
        } __except(EXCEPTION_EXECUTE_HANDLER) {
            text[0] = 0;
        }
        Log("cockpit start: view lookup \"%s\" from %08x", text, unsigned(caller));
    }
    for(uintptr_t start : kStartLookups) {
        if(caller != start) continue;
        const char* wanted = GetConfig().startView;
        int cockpit = realFindView(manager, nullptr, wanted);
        if(cockpit < 0 && strcmp(wanted, "head-cam") != 0) { // a car without that view: the helmet view
            wanted = "head-cam";
            cockpit = realFindView(manager, nullptr, wanted);
        }
        char saved[40]{};
        if(name) strncpy_s(saved, name, _TRUNCATE);
        if(logged++ < 20)
            Log("cockpit start: the race starts in %s (saved view %s, from %08x)", cockpit >= 0 ? wanted : "the saved view",
                saved[0] ? saved : "(none)", unsigned(caller));
        if(cockpit >= 0) return cockpit;
        break;
    }
    return realFindView(manager, nullptr, name);
}

} // namespace

void Install() noexcept {
    const Config& config = GetConfig();
    const build::Site* site = ForBuild(kFindView);
    if(!config.vr || !site) return;
    if(!config.cockpitStart) {
        Log("cockpit start: off (DIRT1VR_COCKPIT_START=0)");
        return;
    }
    MH_STATUS status = build::Matches(*site) ? MH_CreateHook(reinterpret_cast<void*>(site->at), reinterpret_cast<void*>(&HookFindView),
                                                             reinterpret_cast<void**>(&realFindView))
                                             : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(site->at));
    Log("cockpit start: ViewManager::FindView hook at %08x: %s", unsigned(site->at), MH_StatusToString(status));
}

} // namespace dirt1vr::cockpit_start
