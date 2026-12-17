#include "common.h"
#include <MinHook.h>
#include <xinput.h>
#include <algorithm>
#include <cmath>

// Controller rumble strength (DIRT1VR_RUMBLE=PERCENT, 100-400; unset or 100: the game's own).
//
// DiRT drives an Xbox controller's two motors itself, through XInputSetState (xinput1_3), from its
// force feedback system (forcefeedback\effectsetup.xml: surfaces, impacts, the engine at idle),
// mostly weak on a controller. Each motor's level x (0-1) becomes 1 - (1 - x)^(PERCENT / 100): weak
// rumble about PERCENT / 100 times stronger, strong rumble easing towards full, as in DiRT2VR and
// rFactor1VR. Stopping (both motors 0) stays stopping. The log has the strongest levels the game
// asked for and sent, every 10 s while it rumbles.
namespace dirt1vr::pad_rumble {
namespace {

using SetStateFn = DWORD(WINAPI*)(DWORD, XINPUT_VIBRATION*);
SetStateFn realSetState{};
float strength = 1;
WORD gameMax[2]{}, sentMax[2]{};
ULONGLONG loggedAt = 0;
unsigned calls = 0;

WORD Scale(WORD level) {
    if(!level) return 0;
    const double x = level / 65535.0;
    return WORD(std::lround((1 - std::pow(1 - x, double(strength))) * 65535.0));
}

DWORD WINAPI HookSetState(DWORD user, XINPUT_VIBRATION* vibration) {
    if(!vibration) return realSetState(user, vibration);
    XINPUT_VIBRATION sent{Scale(vibration->wLeftMotorSpeed), Scale(vibration->wRightMotorSpeed)};
    if(!calls++) Log("rumble: the game's first rumble command for controller %lu", user);
    gameMax[0] = (std::max)(gameMax[0], vibration->wLeftMotorSpeed);
    gameMax[1] = (std::max)(gameMax[1], vibration->wRightMotorSpeed);
    sentMax[0] = (std::max)(sentMax[0], sent.wLeftMotorSpeed);
    sentMax[1] = (std::max)(sentMax[1], sent.wRightMotorSpeed);
    const ULONGLONG now = GetTickCount64();
    if(now - loggedAt >= 10000 && (gameMax[0] || gameMax[1])) {
        Log("rumble: strongest in the last 10 s: the game %u/%u, sent %u/%u (heavy/light motor, of 65535)", gameMax[0], gameMax[1], sentMax[0],
            sentMax[1]);
        gameMax[0] = gameMax[1] = sentMax[0] = sentMax[1] = 0;
        loggedAt = now;
    }
    return realSetState(user, &sent);
}

} // namespace

void Install() noexcept {
    wchar_t value[8]{};
    const unsigned percent = GetEnvironmentVariableW(L"DIRT1VR_RUMBLE", value, 8) ? unsigned(_wtoi(value)) : 100;
    if(percent <= 100) return;
    strength = float((std::min)(percent, 400u)) / 100;
    const HMODULE xinput = GetModuleHandleW(L"xinput1_3.dll");
    void* target = xinput ? reinterpret_cast<void*>(GetProcAddress(xinput, "XInputSetState")) : nullptr;
    MH_STATUS status = target ? MH_CreateHook(target, reinterpret_cast<void*>(&HookSetState), reinterpret_cast<void**>(&realSetState))
                              : MH_ERROR_FUNCTION_NOT_FOUND;
    if(status == MH_OK) status = MH_EnableHook(target);
    Log("rumble: controller rumble at %.0f%% (XInputSetState hook %s)", strength * 100, MH_StatusToString(status));
}

} // namespace dirt1vr::pad_rumble
