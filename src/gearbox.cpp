#include "common.h"
#include <MinHook.h>
#include <intrin.h>
#include <cstring>

// The gearbox for this launch (DIRT1VR_GEARBOX=auto|manual; unset: the profile's own). DiRT 1 has
// two: automatic and manual (sequential; it has no clutch or H-pattern). Each race's player car
// asks the profile's settings for "transmission" (0x541406, Settings::Find 0x71EBF0: an entry,
// +0x40 its name, +0x48 its value, 0 automatic, else manual) and gets a copy with the chosen value;
// the profile itself is not changed. DIRT1VR_DIRECT_GEARBOX (0.2.6) is read too.
namespace dirt1vr::gearbox {
namespace {

constexpr build::Site kFindSetting[build::Count] = {{0x71EBF0, "53 56 57 8b f9 8b 77 24 3b 77 28 74 1f 8b 5c 24"}};
constexpr uintptr_t kFromCarSetup = 0x541410;

int gearbox = -1; // 0 automatic, 1 manual
using FindSettingFn = BYTE*(__fastcall*)(void* settings, void* edx, const char* name);
FindSettingFn realFindSetting{};
alignas(8) BYTE entryCopy[0xD8 - 0x40]{};

BYTE* __fastcall HookFindSetting(void* settings, void* edx, const char* name) {
    BYTE* entry = realFindSetting(settings, edx, name);
    if(uintptr_t(_ReturnAddress()) != kFromCarSetup || !entry || !name || strcmp(name, "transmission") != 0) return entry;
    memcpy(entryCopy, entry, sizeof entryCopy);
    const int own = *reinterpret_cast<const int*>(entry + 8);
    *reinterpret_cast<int*>(entryCopy + 8) = gearbox;
    static int logged = 0;
    if(logged++ < 4) Log("gearbox: %s for this race (the profile's: %s)", gearbox ? "manual" : "automatic", own ? "manual" : "automatic");
    return entryCopy;
}

} // namespace

void Install() noexcept {
    wchar_t option[32]{};
    if(!GetEnvironmentVariableW(L"DIRT1VR_GEARBOX", option, 32) && !GetEnvironmentVariableW(L"DIRT1VR_DIRECT_GEARBOX", option, 32)) return;
    gearbox = _wcsicmp(option, L"auto") == 0 ? 0 : _wcsicmp(option, L"manual") == 0 ? 1 : -1;
    if(gearbox < 0) return;
    const build::Site* find = ForBuild(kFindSetting);
    MH_STATUS status = MH_ERROR_NOT_EXECUTABLE;
    if(find && build::Matches(*find)) {
        void* at = reinterpret_cast<void*>(find->at);
        status = MH_CreateHook(at, reinterpret_cast<void*>(&HookFindSetting), reinterpret_cast<void**>(&realFindSetting));
        if(status == MH_OK) status = MH_EnableHook(at);
    }
    if(status != MH_OK) {
        Log("gearbox: the choice is not available for this DiRT.exe (%s): the profile's is used", MH_StatusToString(status));
        return;
    }
    Log("gearbox: %s for every race of this launch", gearbox ? "manual" : "automatic");
}

} // namespace dirt1vr::gearbox
