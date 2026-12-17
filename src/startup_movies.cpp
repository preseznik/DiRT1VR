#include "common.h"
#include <MinHook.h>
#include <cstring>

// DIRT1VR_SKIP_INTRO=1: the intro movie (video\cmr_intro.bik, cmr_intro_us.bik) does not play at
// start. DiRT opens its movies through binkw32.dll's BinkOpen; a null answer for the intro is what
// the game sees when the file is missing, and it goes straight on to the title screen. No game file
// is changed. Other movies (credits, the unlock movie) play as before.
namespace dirt1vr::startup_movies {
namespace {

using BinkOpenFn = void*(__stdcall*)(const char* name, unsigned flags);
BinkOpenFn realBinkOpen{};
unsigned logged = 0;

void* __stdcall HookBinkOpen(const char* name, unsigned flags) {
    char text[MAX_PATH]{};
    __try {
        if(name) strncpy_s(text, name, _TRUNCATE);
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        text[0] = 0;
    }
    const char* leaf = strrchr(text, '\\');
    if(const char* slash = strrchr(text, '/'); slash > leaf) leaf = slash;
    leaf = leaf ? leaf + 1 : text;
    const bool intro = _strnicmp(leaf, "cmr_intro", 9) == 0;
    if(logged++ < 10) Log("movies: %s %s", intro ? "skipped" : "playing", text);
    return intro ? nullptr : realBinkOpen(name, flags);
}

} // namespace

void Install() noexcept {
    wchar_t value[4]{};
    if(!(GetEnvironmentVariableW(L"DIRT1VR_SKIP_INTRO", value, 4) == 1 && value[0] == L'1')) return;
    const HMODULE bink = GetModuleHandleW(L"binkw32.dll");
    void* target = bink ? reinterpret_cast<void*>(GetProcAddress(bink, "_BinkOpen@8")) : nullptr;
    MH_STATUS status = target ? MH_CreateHook(target, reinterpret_cast<void*>(&HookBinkOpen), reinterpret_cast<void**>(&realBinkOpen))
                              : MH_ERROR_FUNCTION_NOT_FOUND;
    if(status == MH_OK) status = MH_EnableHook(target);
    Log("movies: intro skipped (BinkOpen hook %s)", MH_StatusToString(status));
}

} // namespace dirt1vr::startup_movies
