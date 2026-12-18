#include "common.h"
#include <MinHook.h>
#include <intrin.h>

// Keeps DiRT rendering in VR while its window is being moved or sized.
//
// The window object's message handler (0x8D7C80 region) pauses the game on WM_ENTERSIZEMOVE and
// resumes it on WM_EXITSIZEMOVE through Window::SetPaused (0x8D7AF0, thiscall(bool), ret 4: the
// flag at +0x221). While it is set, the render thread sits in a GetMessage loop (0x8D7980), so no
// frame reaches the headset; in xr-sim runs the game stopped presenting a few seconds after start
// and never resumed. In VR a pause request is logged and refused. On the monitor it is refused
// while the direct start walks the menus (its keys would wait for a paused game), and with
// background play (DIRT1VR_BACKGROUND_PLAY=1, background_play.cpp) always.
namespace dirt1vr::direct_start { bool Walking() noexcept; bool Requested() noexcept; }
namespace dirt1vr::window_pause {
namespace {

constexpr build::Site kSetPaused[build::Count] = {
    {0x8D7AF0, "8b 44 24 04 56 8b f1 8b 8e 9c 01 00 00 88 86 21 02 00 00"},
};
using SetPausedFn = void(__fastcall*)(void* window, void* edx, uint32_t paused);
SetPausedFn realSetPaused{};
unsigned refused = 0;
bool background = false;

void __fastcall HookSetPaused(void* window, void*, uint32_t paused) {
    if((paused & 0xFF) && (GetConfig().vr || background || direct_start::Walking())) {
        if(++refused <= 5)
            Log("window: the game asked to pause (its window moved, sized or behind another window; from %08x); %s keeps it running",
                unsigned(uintptr_t(_ReturnAddress())), GetConfig().vr ? "VR" : background ? "background play" : "the direct start");
        paused = 0;
    }
    realSetPaused(window, nullptr, paused);
}

} // namespace

void Install() noexcept {
    const build::Site* site = ForBuild(kSetPaused);
    wchar_t value[4]{};
    background = GetEnvironmentVariableW(L"DIRT1VR_BACKGROUND_PLAY", value, 4) == 1 && value[0] == L'1';
    if((!GetConfig().vr && !background && !direct_start::Requested()) || !site) return;
    MH_STATUS status = build::Matches(*site) ? MH_CreateHook(reinterpret_cast<void*>(site->at), reinterpret_cast<void*>(&HookSetPaused),
                                                             reinterpret_cast<void**>(&realSetPaused))
                                             : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(site->at));
    Log("window: pause hook at %08x: %s", unsigned(site->at), MH_StatusToString(status));
}

} // namespace dirt1vr::window_pause
