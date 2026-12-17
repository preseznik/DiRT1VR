#include "common.h"
#include "game_build.h"
#include <MinHook.h>
#include <cstring>
#include <iterator>
#include <algorithm>
#include <cstdio>
#include <intrin.h>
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
Watched watched[160];
unsigned watchedCount = 0;
unsigned registered = 0;

bool __fastcall HookRegister(void* store, void* edx, void* datum, const char* nameSpace, const char* name) {
    if(name && !IsBadStringPtrA(name, 64)) {
        ++registered;
        const uintptr_t vtable = datum && !IsBadReadPtr(datum, 4) ? *static_cast<uintptr_t*>(datum) : 0;
        const bool interesting = !strncmp(name, "sr_", 3) || !strncmp(name, "se_", 3) || !strncmp(name, "tt_", 3) ||
                                 vtable == 0xAB01C8 || vtable == 0xAC06DC || !strcmp(name, "ch_event");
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

// IntDatum::Set 0x88C6F0 thiscall(datum, value) ret 4, shared by many int datums: for the watched
// ones, the caller (return address) and its registers, once per caller, to find the list widget.
constexpr build::Site kSet = {0x88C6F0, "8b 44 24 04 89 41 08 c2 04 00"};
void* realSet{};
struct SetCall { uintptr_t ret, ebx, esi, edi, ebp; const void* datum; int value; };
SetCall setCalls[32];
volatile LONG setCallCount = 0;
// Rally World's list widgets (combo_database_*): items vector at +0x138/+0x13C (8 bytes each),
// vtable slot 27 GetItemText thiscall(widget, index, 0, 0) ret 0xC.
constexpr uintptr_t kListVtables[] = {0xAAF140, 0xAAF380, 0xAAF020, 0xAAF2F0, 0xAAF1D0, 0xAAF260};
using ItemTextFn = const char*(__fastcall*)(void* widget, void* edx, int index, int a, int b);
void DumpList(const char* datum, uintptr_t widget, int value) {
    if(widget < 0x10000 || IsBadReadPtr(reinterpret_cast<void*>(widget), 0x140)) return;
    const uintptr_t vtable = *reinterpret_cast<const uintptr_t*>(widget);
    if(std::find(std::begin(kListVtables), std::end(kListVtables), vtable) == std::end(kListVtables)) return;
    const uintptr_t begin = *reinterpret_cast<const uintptr_t*>(widget + 0x138), end = *reinterpret_cast<const uintptr_t*>(widget + 0x13C);
    const int count = begin ? int((end - begin) / 8) : 0;
    char text[1400]{};
    size_t used = 0;
    const ItemTextFn itemText = reinterpret_cast<ItemTextFn>((*reinterpret_cast<void***>(widget))[27]);
    for(int i = 0; i < count && used < sizeof text - 80; ++i) {
        const char* s = itemText(reinterpret_cast<void*>(widget), nullptr, i, 0, 0);
        used += sprintf_s(text + used, sizeof text - used, "%s%d:%s", i ? " | " : "", i, s && !IsBadStringPtrA(s, 64) ? s : "?");
    }
    Log("fe list: %s (widget %08x) = %d of %d: %s", datum, unsigned(widget), value, count, text);
}

void __stdcall NoteSet(SetCall* call) {
    for(unsigned i = 0; i < watchedCount; ++i)
        if(watched[i].datum == call->datum && !strncmp(watched[i].name, "sr_", 3)) DumpList(watched[i].name, call->esi, call->value);
    for(unsigned i = 0; i < watchedCount; ++i)
        if(watched[i].datum == call->datum) {
            const LONG n = setCallCount;
            for(LONG j = 0; j < n; ++j)
                if(setCalls[j].ret == call->ret && setCalls[j].datum == call->datum) return;
            if(n < LONG(std::size(setCalls))) {
                setCalls[n] = *call;
                setCallCount = n + 1;
                Log("fe data: set %s = %d from %08x ebx %08x esi %08x edi %08x ebp %08x", watched[i].name, call->value, unsigned(call->ret),
                    unsigned(call->ebx), unsigned(call->esi), unsigned(call->edi), unsigned(call->ebp));
                // the objects the registers point at: their first 0x40 bytes
                for(uintptr_t reg : {call->esi, call->edi, call->ebx, call->ebp})
                    if(reg > 0x10000 && !IsBadReadPtr(reinterpret_cast<void*>(reg), 0x40)) {
                        const uint32_t* q = reinterpret_cast<const uint32_t*>(reg);
                        Log("    %08x: %08x %08x %08x %08x %08x %08x %08x %08x %08x %08x %08x %08x %08x %08x %08x %08x", unsigned(reg), q[0], q[1], q[2], q[3], q[4],
                            q[5], q[6], q[7], q[8], q[9], q[10], q[11], q[12], q[13], q[14], q[15]);
                    }
            }
            return;
        }
}
__declspec(naked) void HookSet() {
    __asm {
        push dword ptr [esp + 4]  // value
        push ecx                  // datum
        push ebp
        push edi
        push esi
        push ebx
        push dword ptr [esp + 24] // return address
        push esp                  // SetCall*
        call NoteSet
        mov ecx, [esp + 20]       // the datum again (NoteSet may change ecx)
        add esp, 28
        jmp dword ptr [realSet]
    }
}

// The frontend's message queue: MessageQueue::Post 0x453140 thiscall(queue, message) ret 4. A
// message: vtable at +0, the sending node's path (char*) at +4, a char[32] (a link id) at +8.
// State::RequestLink 0x468AA0 thiscall(state, const char* link) ret 4 posts the link message of a
// state (its id: char[32] at +8). Logged to learn the flow of Rally World's single race.
constexpr build::Site kPost = {0x453140, "53 55 56 8b 74 24 10 8b 06 8b 50 04 8b d9 57 8b"};
constexpr build::Site kRequestLink = {0x468AA0, "83 ec 30 56 57 8b 7c 24 3c 85 ff 8b f1 74 43 68"};
using PostFn = void(__fastcall*)(void* queue, void* edx, const BYTE* message);
using RequestLinkFn = void(__fastcall*)(BYTE* state, void* edx, const char* link);
PostFn realPost{};
RequestLinkFn realRequestLink{};
const char* Text(const void* p, size_t max) {
    return p && !IsBadReadPtr(p, max) && !IsBadStringPtrA(static_cast<const char*>(p), max) ? static_cast<const char*>(p) : "?";
}
void __fastcall HookPost(void* queue, void* edx, const BYTE* message) {
    if(message && !IsBadReadPtr(message, 0x28)) {
        char link[33]{};
        memcpy(link, message + 8, 32);
        for(char& c : link) if(c && (c < 32 || c > 126)) return realPost(queue, edx, message); // not a link message
        const char* from = Text(*reinterpret_cast<const char* const*>(message + 4), 200);
        static const char* const kQuiet[] = {"disable", "enable", "invisible", "visible", "fade_on", "fade_off", "circle_rotate", "circle_rotate_stop"};
        if(!link[0] || from[0] == 'O' || std::any_of(std::begin(kQuiet), std::end(kQuiet), [&](const char* q) { return !strcmp(link, q); }))
            return realPost(queue, edx, message);
        Log("flow: post %08x from \"%s\" \"%s\" (caller %08x)", unsigned(*reinterpret_cast<const uintptr_t*>(message)),
            from, link, unsigned(uintptr_t(_ReturnAddress())));
    }
    realPost(queue, edx, message);
}
void __fastcall HookRequestLink(BYTE* state, void* edx, const char* link) {
    if(link && !IsBadStringPtrA(link, 32) && link[0] && strcmp(link, "disable"))
    Log("flow: state %08x \"%.32s\" (vtable %08x) requests link \"%s\" (caller %08x)", unsigned(uintptr_t(state)),
        state && !IsBadReadPtr(state, 0x28) ? reinterpret_cast<const char*>(state + 8) : "?", state ? unsigned(*reinterpret_cast<uintptr_t*>(state)) : 0,
        Text(link, 32), unsigned(uintptr_t(_ReturnAddress())));
    realRequestLink(state, edx, link);
}

// State::Process 0x468B70 thiscall(state): each active state, each frame; its phase at +0x70.
// Logs a state's phase when it changes (widgets left out), to see which screens are on.
constexpr build::Site kProcess = {0x468B70, "83 ec 2c 56 8d 44 24 10 68 87 d5 ad 00 50 8b f1"};
using ProcessFn = void(__fastcall*)(BYTE* state, void* edx);
ProcessFn realProcess{};
struct Seen { BYTE* state; int phase; };
Seen seen[512];
unsigned seenCount = 0, processLogs = 0;
void __fastcall HookProcess(BYTE* state, void* edx) {
    __try {
        const char* id = reinterpret_cast<const char*>(state + 8);
        const int phase = *reinterpret_cast<const int*>(state + 0x70);
        static const char* const kWidgets[] = {"item_", "button", "list_", "pane_", "title", "image", "text", "help", "icon", "arrow", "bar"};
        bool widget = false;
        for(const char* w : kWidgets) widget |= !strncmp(id, w, strlen(w));
        if(!widget && processLogs < 600) {
            unsigned i = 0;
            while(i < seenCount && seen[i].state != state) ++i;
            if(i == seenCount && seenCount < 512) seen[seenCount++] = {state, -1};
            if(i < 512 && seen[i].phase != phase) {
                seen[i].phase = phase;
                ++processLogs;
                Log("flow: state %08x \"%.32s\" (vtable %08x) phase %d", unsigned(uintptr_t(state)), id, unsigned(*reinterpret_cast<uintptr_t*>(state)), phase);
            }
        }
    } __except(EXCEPTION_EXECUTE_HANDLER) {
    }
    realProcess(state, edx);
}

} // namespace

void Install() noexcept {
    wchar_t value[4]{};
    if(!GetEnvironmentVariableW(L"DIRT1VR_FE_WATCH", value, 4) || (value[0] != L'1' && value[0] != L'2')) return;
    MH_STATUS status = MH_OK;
    // 2: only the flow's messages (the direct start keeps its own Register and Set hooks)
    if(value[0] == L'1') {
    status = build::Matches(kRegister) ? MH_CreateHook(reinterpret_cast<void*>(kRegister.at), reinterpret_cast<void*>(&HookRegister),
                                                                 reinterpret_cast<void**>(&realRegister))
                                                 : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(kRegister.at));
    Log("fe data watch: Register hook at %08x: %s", unsigned(kRegister.at), MH_StatusToString(status));
    status = build::Matches(kSet) ? MH_CreateHook(reinterpret_cast<void*>(kSet.at), reinterpret_cast<void*>(&HookSet), &realSet) : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(kSet.at));
    Log("fe data watch: IntDatum::Set hook at %08x: %s", unsigned(kSet.at), MH_StatusToString(status));
    }
    status = build::Matches(kPost) ? MH_CreateHook(reinterpret_cast<void*>(kPost.at), reinterpret_cast<void*>(&HookPost), reinterpret_cast<void**>(&realPost))
                                   : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(kPost.at));
    Log("fe data watch: MessageQueue::Post hook at %08x: %s", unsigned(kPost.at), MH_StatusToString(status));
    status = build::Matches(kRequestLink) ? MH_CreateHook(reinterpret_cast<void*>(kRequestLink.at), reinterpret_cast<void*>(&HookRequestLink),
                                                          reinterpret_cast<void**>(&realRequestLink))
                                          : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(kRequestLink.at));
    Log("fe data watch: State::RequestLink hook at %08x: %s", unsigned(kRequestLink.at), MH_StatusToString(status));
    status = build::Matches(kProcess) ? MH_CreateHook(reinterpret_cast<void*>(kProcess.at), reinterpret_cast<void*>(&HookProcess),
                                                      reinterpret_cast<void**>(&realProcess))
                                      : MH_ERROR_UNSUPPORTED_FUNCTION;
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(kProcess.at));
    Log("fe data watch: State::Process hook at %08x: %s", unsigned(kProcess.at), MH_StatusToString(status));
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
