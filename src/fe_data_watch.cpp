#include "common.h"
#include "game_build.h"
#include <MinHook.h>
#include <cstring>
#include <iterator>
#ifdef DIRT1VR_TEST_HOOKS

// Test builds only, DIRT1VR_FE_WATCH=1: the frontend's named data (Rally World's choices and
// others). FrontendData::Register 0x455420 thiscall(store, datum, nameSpace, name) ret 0xC files a
// datum under a name; Rally World's single race keeps its choices in "sr_discipline", "sr_country",
// "sr_track", "sr_carclass", "sr_car", "sr_livery", "sr_laps" (12-byte datums, vtable 0xAB3F18,
// an int at +8). Logs every registered name once, and the watched names' values when they change.
// For the direct stage start (what the values mean).
namespace dirt1vr::fe_watch {
namespace {

constexpr build::Site kRegister = {0x455420, "83 ec 24 53 56 57 8b 7c 24 34 32 db 85 ff"};
using RegisterFn = bool(__fastcall*)(void* store, void* edx, void* datum, const char* nameSpace, const char* name);
RegisterFn realRegister{};

struct Watched { char name[40]; const BYTE* datum; uintptr_t vtable; int last; };
Watched watched[64];
unsigned watchedCount = 0;
unsigned registered = 0;

bool __fastcall HookRegister(void* store, void* edx, void* datum, const char* nameSpace, const char* name) {
    if(name && !IsBadStringPtrA(name, 64)) {
        ++registered;
        const bool interesting = !strncmp(name, "sr_", 3) || !strncmp(name, "se_", 3) || !strncmp(name, "tt_", 3);
        if(registered <= 400 || interesting)
            Log("fe data: register %s%s datum %p vtable %08x", nameSpace && !IsBadStringPtrA(nameSpace, 64) ? nameSpace : "", name, datum,
                datum ? unsigned(*static_cast<uintptr_t*>(datum)) : 0);
        if(interesting && datum && watchedCount < std::size(watched)) {
            Watched& w = watched[watchedCount++];
            strncpy_s(w.name, name, _TRUNCATE);
            w.datum = static_cast<const BYTE*>(datum);
            w.vtable = *static_cast<uintptr_t*>(datum);
            w.last = 0x7FFFFFFF;
        }
    }
    return realRegister(store, edx, datum, nameSpace, name);
}

} // namespace

void Install() noexcept {
    wchar_t value[4]{};
    if(!GetEnvironmentVariableW(L"DIRT1VR_FE_WATCH", value, 4) || value[0] != L'1') return;
    MH_STATUS status = build::Matches(kRegister) ? MH_CreateHook(reinterpret_cast<void*>(kRegister.at), reinterpret_cast<void*>(&HookRegister),
                                                                 reinterpret_cast<void**>(&realRegister))
                                                 : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(kRegister.at));
    Log("fe data watch: Register hook at %08x: %s", unsigned(kRegister.at), MH_StatusToString(status));
}

// Called once a frame (Present): DIRT1VR_FE_SET="sr_track=1,sr_car=2" keeps those values set,
// then logs the watched datums whose int at +8 changed.
void Tick() noexcept {
    static char sets[256] = "?";
    if(sets[0] == '?' && !GetEnvironmentVariableA("DIRT1VR_FE_SET", sets, sizeof sets)) sets[0] = 0;
    for(const char* p = sets; *p;) {
        const char* end = strchr(p, ',');
        const size_t length = end ? size_t(end - p) : strlen(p);
        const char* equals = static_cast<const char*>(memchr(p, '=', length));
        if(equals)
            for(unsigned i = 0; i < watchedCount; ++i)
                if(strlen(watched[i].name) == size_t(equals - p) && !strncmp(watched[i].name, p, equals - p) && !IsBadWritePtr(const_cast<BYTE*>(watched[i].datum), 12))
                    *reinterpret_cast<int*>(const_cast<BYTE*>(watched[i].datum) + 8) = atoi(equals + 1);
        p += length + (end ? 1 : 0);
    }
    for(unsigned i = 0; i < watchedCount; ++i) {
        Watched& w = watched[i];
        if(IsBadReadPtr(w.datum, 12) || *reinterpret_cast<const uintptr_t*>(w.datum) != w.vtable) continue;
        const int value = *reinterpret_cast<const int*>(w.datum + 8);
        if(value == w.last) continue;
        w.last = value;
        char text[80]{};
        const char* s = *reinterpret_cast<const char* const*>(w.datum + 8);
        if(!IsBadStringPtrA(s, 40) && s && s[0] >= 'a' && s[0] <= 'z') strncpy_s(text, s, 40);
        Log("fe data: %s = %d (%08x) %s", w.name, value, unsigned(value), text);
    }
}

} // namespace dirt1vr::fe_watch
#endif
