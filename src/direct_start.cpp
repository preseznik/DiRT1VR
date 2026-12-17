#include "common.h"
#include "game_build.h"
#include "input_filter.h"
#include "stereo.h"
#include <MinHook.h>
#include <algorithm>
#include <atomic>
#include <cstdio>
#include <cstring>
#include <iterator>
#include <string>
#include <vector>

// Direct stage start: from the title screen straight into a Rally World single race the launcher
// chose, by walking DiRT's own menus with key presses, the way a player would. DiRT 1 has no
// command line or config start (DiRT 2's "-demo <config.xml>" does not exist here).
//
//   DIRT1VR_DIRECT_START="discipline|country|track|carclass|car|laps": the lists' database names
//   (cmr6db_..., as the scan writes them) and 1-5 laps.
//   DIRT1VR_DIRECT_SCAN=<file>: walks every discipline/country (tracks) and discipline/car class
//   (cars) the player's Rally World offers, writes them to <file> as JSON and closes DiRT.
//
// What it reads (DiRT.exe 1.21, found with the test build's fe_data_watch.cpp):
//   FrontendData::Register 0x455420 thiscall(store, datum, nameSpace, name) ret 0xC: the named
//   frontend data. Rally World's single race keeps each list's position in an int datum
//   (vtable 0xAB3F18, value at +8): sr_discipline, sr_country, sr_track, sr_carclass, sr_car,
//   sr_livery, sr_laps. Bool datums (vtable 0xAB01C8, +8) mark the way: profile_check_disabled
//   (the title's Enter was taken), silent_signin_done (the profile is loaded: the main menu),
//   loading_race.
//   IntDatum::Set 0x88C6F0 thiscall(datum, value) ret 4: called by each list widget
//   (combo_database_*: discipline 0xAAF140, country 0xAAF380, track 0xAAF020, car class 0xAAF2F0,
//   car 0xAAF1D0) with the widget in esi; the widget's items are at +0x138/+0x13C (8 bytes each)
//   and its vtable slot 27 GetItemText thiscall(widget, index, 0, 0) ret 0xC names one.
// The menus: the title screen takes Enter; the profile loads by itself; on the main menu
// Right, Right, Enter opens Rally World on its single race pane (sr_laps is set then); there Down
// moves to the next list and Left/Right change it; Enter goes on (difficulty, service area) until
// loading_race.
namespace dirt1vr::direct_start {
namespace {

constexpr build::Site kRegister[build::Count] = {{0x455420, "83 ec 24 53 56 57 8b 7c 24 34 32 db 85 ff"}};
constexpr build::Site kSet[build::Count] = {{0x88C6F0, "8b 44 24 04 89 41 08 c2 04 00"}};
constexpr uintptr_t kIntDatum = 0xAB3F18, kBoolDatum = 0xAB01C8;

enum List { kDiscipline, kCountry, kTrack, kCarClass, kCar, kLivery, kLaps, kListCount };
const char* const kDatumNames[kListCount] = {"sr_discipline", "sr_country", "sr_track", "sr_carclass", "sr_car", "sr_livery", "sr_laps"};
constexpr uintptr_t kWidgetVtables[kListCount] = {0xAAF140, 0xAAF380, 0xAAF020, 0xAAF2F0, 0xAAF1D0, 0xAAF260, 0};
enum Flag { kTitleDone, kSignedIn, kLoadingRace, kFlagCount };
const char* const kFlagNames[kFlagCount] = {"profile_check_disabled", "silent_signin_done", "loading_race"};

using RegisterFn = bool(__fastcall*)(void* store, void* edx, void* datum, const char* nameSpace, const char* name);
using ItemTextFn = const char*(__fastcall*)(void* widget, void* edx, int index, int a, int b);
RegisterFn realRegister{};
void* realSet{};

BYTE* datums[kListCount]{};
BYTE* flags[kFlagCount]{};
std::atomic<uintptr_t> widgets[kListCount]{};
std::atomic<unsigned> lapsSets{0}; // sr_laps set calls: Rally World's pane opening sets it

std::atomic<bool> walking{false}; // the menus are being walked: DiRT keeps running without the focus
std::string target[kListCount - 1]; // names; laps as a number
int targetLaps = 3;
std::wstring scanFile;

int Value(BYTE* datum) {
    return datum && !IsBadReadPtr(datum, 12) && *reinterpret_cast<uintptr_t*>(datum) == kIntDatum ? *reinterpret_cast<int*>(datum + 8) : -1;
}
bool On(Flag f) {
    BYTE* d = flags[f];
    return d && !IsBadReadPtr(d, 12) && *reinterpret_cast<uintptr_t*>(d) == kBoolDatum && *reinterpret_cast<BYTE*>(d + 8);
}

bool __fastcall HookRegister(void* store, void* edx, void* datum, const char* nameSpace, const char* name) {
    if(datum && name && !IsBadStringPtrA(name, 64)) {
        for(int i = 0; i < kListCount; ++i)
            if(!strcmp(name, kDatumNames[i])) datums[i] = static_cast<BYTE*>(datum);
        for(int i = 0; i < kFlagCount; ++i)
            if(!strcmp(name, kFlagNames[i])) flags[i] = static_cast<BYTE*>(datum);
    }
    return realRegister(store, edx, datum, nameSpace, name);
}

void __stdcall NoteSet(const void* datum, uintptr_t esi) {
    for(int i = 0; i < kListCount; ++i) {
        if(datum != datums[i]) continue;
        if(i == kLaps) ++lapsSets;
        if(kWidgetVtables[i] && esi > 0x10000 && !IsBadReadPtr(reinterpret_cast<void*>(esi), 0x140) &&
           *reinterpret_cast<uintptr_t*>(esi) == kWidgetVtables[i])
            widgets[i] = esi;
    }
}
__declspec(naked) void HookSet() {
    __asm {
        push ecx
        push esi
        push ecx
        call NoteSet
        pop ecx
        jmp dword ptr [realSet]
    }
}

// One item's name into `out` (empty when unreadable); the widget's item count, -1 when unreadable.
int ReadItem(uintptr_t widget, int index, char* out, size_t size) {
    out[0] = 0;
    __try {
        const uintptr_t begin = *reinterpret_cast<const uintptr_t*>(widget + 0x138), end = *reinterpret_cast<const uintptr_t*>(widget + 0x13C);
        const int count = begin && end >= begin ? int((end - begin) / 8) : 0;
        if(index >= 0 && index < count) {
            const auto text = reinterpret_cast<ItemTextFn>((*reinterpret_cast<void***>(widget))[27]);
            const char* s = text(reinterpret_cast<void*>(widget), nullptr, index, 0, 0);
            if(s && !IsBadStringPtrA(s, 128)) strncpy_s(out, size, s, _TRUNCATE);
        }
        return count;
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return -1;
    }
}

// The list's item names (empty when the widget is not known or empty).
std::vector<std::string> Items(List list) {
    std::vector<std::string> names;
    const uintptr_t widget = widgets[list];
    if(!widget || IsBadReadPtr(reinterpret_cast<void*>(widget), 0x140)) return names;
    char name[128];
    const int count = ReadItem(widget, -1, name, sizeof name);
    for(int i = 0; i < count && i < 200; ++i) {
        ReadItem(widget, i, name, sizeof name);
        names.emplace_back(name);
    }
    return names;
}

// --- The keys: one at a time, held ~120 ms, through the game's DirectInput keyboard.
std::atomic<int> key{0};           // DIK held now, 0 none
std::atomic<ULONGLONG> keyUntil{0};
bool keyEventDown = false;
int keyEventDik = 0;
DWORD eventSequence = 0x50000000;

HRESULT MenuState(IDirectInputDevice8A*, void* data, HRESULT hr) {
    const int k = key;
    if(!k || GetTickCount64() > keyUntil) return hr;
    if(FAILED(hr)) memset(data, 0, 256);
    static_cast<BYTE*>(data)[k] = 0x80;
    return DI_OK;
}
HRESULT MenuData(IDirectInputDevice8A*, DIDEVICEOBJECTDATA* data, DWORD* count, DWORD capacity, HRESULT hr) {
    const int k = key;
    const bool held = k && GetTickCount64() <= keyUntil;
    if(FAILED(hr)) *count = 0;
    if(held == keyEventDown && (!held || k == keyEventDik)) return FAILED(hr) && keyEventDown ? DI_OK : hr;
    if(*count + 1 > capacity) return hr;
    DIDEVICEOBJECTDATA& event = data[(*count)++];
    event = {};
    event.dwOfs = DWORD(held ? k : keyEventDik);
    event.dwData = held ? 0x80 : 0;
    event.dwTimeStamp = GetTickCount();
    event.dwSequence = ++eventSequence;
    keyEventDown = held;
    keyEventDik = held ? k : 0;
    return DI_OK;
}
void Press(int dik, const char* what) {
    keyUntil = GetTickCount64() + 120;
    key = dik;
    Log("direct start: %s", what);
    Sleep(260); // held, then released (the data filter reports both)
    key = 0;
    Sleep(700); // DiRT's menus drop a key that comes less than about a second after the last

}
constexpr int kEscape = 0x01, kEnter = 0x1C, kRight = 0xCD, kLeft = 0xCB, kUp = 0xC8, kDown = 0xD0;

bool WaitFor(bool (*ready)(), unsigned ms) {
    for(ULONGLONG end = GetTickCount64() + ms; GetTickCount64() < end; Sleep(100))
        if(ready()) return true;
    return ready();
}

// Moves the focused list to position `want`; true when its datum says so.
// The focused list should be `list` (FocusRow just pressed Down to it). A press that changes
// nothing means a key was lost (DiRT drops keys while a pane animates): the focus is still on the
// row above, so that press changed the list above or, on the pane's title, switched panes. The
// opposite key undoes it, then Down again.
bool SetPosition(List list, int want) {
    int recoveries = 0;
    for(int tries = 0; tries < 60; ++tries) {
        const int now = Value(datums[list]);
        if(now == want) return true;
        if(now < 0) return false;
        const bool right = want > now;
        Press(right ? kRight : kLeft, right ? "Right" : "Left");
        Log("direct start: %s was %d, for %d", kDatumNames[list], now, want);
        for(int i = 0; i < 14 && Value(datums[list]) == now; ++i) Sleep(80);
        Sleep(250); // the lists after it are rebuilt
        if(Value(datums[list]) == now) {
            if(++recoveries > 5) return false;
            Log("direct start: %s did not move (at %d, for %d; %zu items; others %d %d %d %d %d %d): undoing and Down again", kDatumNames[list],
                now, want, Items(list).size(), Value(datums[kDiscipline]), Value(datums[kCountry]), Value(datums[kTrack]), Value(datums[kCarClass]),
                Value(datums[kCar]), Value(datums[kLaps]));
            Sleep(1200);
            Press(right ? kLeft : kRight, right ? "Left (undo)" : "Right (undo)");
            Sleep(1500);
            Press(kDown, "Down");
            Sleep(800);
        }
    }
    return Value(datums[list]) == want;
}

int Find(List list, const std::string& name) {
    const std::vector<std::string> items = Items(list);
    for(size_t i = 0; i < items.size(); ++i)
        if(items[i] == name) return int(i);
    std::string all;
    for(const std::string& s : items) all += (all.empty() ? "" : ", ") + s;
    Log("direct start: %s has no %s (it has: %s)", kDatumNames[list], name.c_str(), all.c_str());
    return -1;
}

int focus = -1; // the focused row of the pane: -1 its title, then the lists in order
void FocusRow(int row) {
    while(focus < row) { Press(kDown, "Down"); ++focus; Sleep(150); }
    while(focus > row) { Press(kUp, "Up"); --focus; Sleep(150); }
}

// Title screen to Rally World's single race pane. False (logged) when a step does not come.
bool ToRallyWorld() {
    if(!WaitFor([] { return datums[kLaps] != nullptr && flags[kTitleDone] != nullptr; }, 120000)) {
        Log("direct start: the frontend did not start");
        return false;
    }
    // The title screen (and the intro, when it plays) take Enter; the profile then loads by itself.
    // Enter again until it is signed in (the main menu), never after.
    for(int i = 0; i < 60 && !On(kSignedIn); ++i) {
        Press(kEnter, "Enter (title)");
        Log("direct start: title done %d, signed in %d", On(kTitleDone), On(kSignedIn));
        WaitFor([] { return On(kSignedIn); }, 3000);
    }
    if(!On(kSignedIn)) {
        Log("direct start: the profile did not load");
        return false;
    }
    Log("direct start: signed in");
    Sleep(12000); // the main menu settles (it takes no keys while it flies in)
    // Main menu: Rally World is two tiles right of where it starts. A Right that DiRT drops lands
    // the Enter on the tile before it (Statistics): back out, one more Right, Enter again.
    static unsigned mark;
    mark = lapsSets;
    Press(kRight, "Right (main menu)");
    Press(kRight, "Right (main menu)");
    Press(kEnter, "Enter (Rally World)");
    for(int retry = 0; !WaitFor([] { return lapsSets != mark; }, 8000); ++retry) {
        if(retry == 3) {
            Log("direct start: Rally World did not open");
            return false;
        }
        Log("direct start: Rally World did not open: back, Right, Enter");
        Press(kEscape, "Escape");
        Sleep(2500);
        Press(kRight, "Right (main menu)");
        Press(kEnter, "Enter (Rally World)");
    }
    Sleep(6000); // the pane flies in
    focus = -1;
    return true;
}

// DiRT pauses its frontend while another window has the focus (it asks GetForegroundWindow and
// GetActiveWindow), so a player who clicks back to the launcher would stop the walk at the title
// screen. While walking, both answer with DiRT's own window.
using WindowFn = HWND(WINAPI*)();
WindowFn realForeground{}, realActive{};
BOOL CALLBACK FindOwnWindow(HWND window, LPARAM result) {
    DWORD process = 0;
    GetWindowThreadProcessId(window, &process);
    if(process != GetCurrentProcessId() || !IsWindowVisible(window) || GetWindow(window, GW_OWNER)) return TRUE;
    *reinterpret_cast<HWND*>(result) = window;
    return FALSE;
}
HWND OwnWindow() {
    HWND own{};
    EnumWindows(&FindOwnWindow, reinterpret_cast<LPARAM>(&own));
    return own;
}
HWND WINAPI HookForeground() {
    if(walking) if(HWND own = OwnWindow()) return own;
    return realForeground();
}
HWND WINAPI HookActive() {
    if(walking) if(HWND own = OwnWindow()) return own;
    return realActive();
}
void HookFocus() {
    HMODULE user32 = GetModuleHandleW(L"user32.dll");
    MH_STATUS status[2]{MH_ERROR_FUNCTION_NOT_FOUND, MH_ERROR_FUNCTION_NOT_FOUND};
    const char* names[2] = {"GetForegroundWindow", "GetActiveWindow"};
    void* hooks[2] = {reinterpret_cast<void*>(&HookForeground), reinterpret_cast<void*>(&HookActive)};
    void** reals[2] = {reinterpret_cast<void**>(&realForeground), reinterpret_cast<void**>(&realActive)};
    for(int i = 0; i < 2; ++i) {
        void* function = user32 ? reinterpret_cast<void*>(GetProcAddress(user32, names[i])) : nullptr;
        if(!function) continue;
        status[i] = MH_CreateHook(function, hooks[i], reals[i]);
        if(status[i] == MH_OK) status[i] = MH_EnableHook(function);
    }
    Log("direct start: focus hooks GetForegroundWindow %s, GetActiveWindow %s", MH_StatusToString(status[0]), MH_StatusToString(status[1]));
}

// A scan that cannot finish says why in <file>.error (the launcher shows it) and closes DiRT.
void ScanFailed(const char* why) {
    const std::wstring path = scanFile + L".error";
    FILE* file{};
    if(!_wfopen_s(&file, path.c_str(), L"wb") && file) {
        fputs(why, file);
        fclose(file);
    }
    Log("direct start: scan stopped (%s): closing DiRT", why);
    LogFlush();
    TerminateProcess(GetCurrentProcess(), 1);
}

void Fail(const char* why) {
    walking = false;
    if(!scanFile.empty()) ScanFailed(why);
    Log("direct start: stopped (%s); the menus are the player's now", why);
    LogFlush();
}

DWORD WINAPI Start(void*) {
    if(!ToRallyWorld()) { Fail("the menus did not reach Rally World"); return 0; }
    for(int list = kDiscipline; list <= kCar; ++list) {
        FocusRow(list);
        Sleep(300);
        const int want = Find(List(list), target[list]);
        if(want < 0 || !SetPosition(List(list), want)) {
            Fail(kDatumNames[list]);
            return 0;
        }
        Sleep(300);
    }
    FocusRow(kLaps);
    if(!SetPosition(kLaps, targetLaps - 1)) Log("direct start: laps stay %d", Value(datums[kLaps]) + 1);
    Log("direct start: %s, %s, %s, %s, %s, %d laps: going to the race", target[0].c_str(), target[1].c_str(), target[2].c_str(),
        target[3].c_str(), target[4].c_str(), targetLaps);
    for(int i = 0; i < 12 && !On(kLoadingRace); ++i) {
        Press(kEnter, "Enter");
        WaitFor([] { return On(kLoadingRace); }, 4000);
    }
    if(!On(kLoadingRace)) {
        Fail("the race did not load");
        return 0;
    }
    walking = false;
    Log("direct start: the race is loading");
    // Rallycross and other heat events stop on a service area first ("Press Enter to start
    // the race"); loading_race is already set there. In VR the player's car shows the race is on;
    // until it does, Enter (Race) again after each wait.
    if(GetConfig().vr) {
        for(int i = 0; i < 4; ++i) {
            if(WaitFor([] { char id[16]; stereo::PlayerCar(id); return id[0] != 0; }, 30000)) break;
            Log("direct start: no car yet (a service area?): Enter");
            Press(kEnter, "Enter (Race)");
        }
    }
    LogFlush();
    return 0;
}

std::string Json(const std::string& s) {
    std::string out;
    for(char c : s) {
        if(c == '"' || c == '\\') out += '\\';
        if(BYTE(c) >= 0x20) out += c;
    }
    return '"' + out + '"';
}

DWORD WINAPI Scan(void*) {
    if(!ToRallyWorld()) { Fail("DiRT's menus did not reach Rally World: the title screen or the main menu did not take the keys"); return 0; }
    std::string json = "{\n  \"disciplines\": [";
    FocusRow(kDiscipline);
    const std::vector<std::string> disciplines = Items(kDiscipline);
    for(size_t d = 0; d < disciplines.size(); ++d) {
        FocusRow(kDiscipline);
        if(!SetPosition(kDiscipline, int(d))) { Fail("scan: discipline"); return 0; }
        Sleep(300);
        json += std::string(d ? "," : "") + "\n    {\"id\": " + Json(disciplines[d]) + ", \"countries\": [";
        FocusRow(kCountry);
        const std::vector<std::string> countries = Items(kCountry);
        for(size_t c = 0; c < countries.size(); ++c) {
            FocusRow(kCountry);
            if(!SetPosition(kCountry, int(c))) { Fail("scan: country"); return 0; }
            Sleep(300);
            json += std::string(c ? "," : "") + "\n      {\"id\": " + Json(countries[c]) + ", \"tracks\": [";
            const std::vector<std::string> tracks = Items(kTrack);
            for(size_t t = 0; t < tracks.size(); ++t) json += (t ? ", " : "") + Json(tracks[t]);
            json += "]}";
        }
        json += "],\n      \"classes\": [";
        FocusRow(kCarClass);
        const std::vector<std::string> classes = Items(kCarClass);
        for(size_t k = 0; k < classes.size(); ++k) {
            FocusRow(kCarClass);
            if(!SetPosition(kCarClass, int(k))) { Fail("scan: car class"); return 0; }
            Sleep(300);
            json += std::string(k ? "," : "") + "\n      {\"id\": " + Json(classes[k]) + ", \"cars\": [";
            const std::vector<std::string> cars = Items(kCar);
            for(size_t c = 0; c < cars.size(); ++c) json += (c ? ", " : "") + Json(cars[c]);
            json += "]}";
        }
        json += "]}";
    }
    json += "\n  ]\n}\n";
    const std::wstring temp = scanFile + L".tmp";
    FILE* file{};
    if(!_wfopen_s(&file, temp.c_str(), L"wb") && file) {
        fwrite(json.data(), 1, json.size(), file);
        fclose(file);
        MoveFileExW(temp.c_str(), scanFile.c_str(), MOVEFILE_REPLACE_EXISTING);
        Log("direct start: scan written (%zu disciplines): closing DiRT", disciplines.size());
    } else {
        ScanFailed("the lists could not be written");
    }
    walking = false;
    LogFlush();
    TerminateProcess(GetCurrentProcess(), 0);
    return 0;
}

bool ParseTarget(const wchar_t* text) {
    char narrow[600]{};
    WideCharToMultiByte(CP_UTF8, 0, text, -1, narrow, sizeof narrow - 1, nullptr, nullptr);
    std::string fields[kListCount - 1];
    int n = 0;
    for(const char* p = narrow; *p && n < kListCount - 1; ++n) {
        const char* bar = strchr(p, '|');
        fields[n] = bar ? std::string(p, bar) : std::string(p);
        p = bar ? bar + 1 : p + strlen(p);
    }
    if(n < 6) return false;
    for(int i = 0; i < 5; ++i) {
        if(fields[i].empty() || fields[i].size() > 120) return false;
        target[i] = fields[i];
    }
    targetLaps = atoi(fields[5].c_str());
    return targetLaps >= 1 && targetLaps <= 5;
}

} // namespace

bool Walking() noexcept { return walking; }

// Before input::Install: whether a direct start or scan is asked for (it needs the keyboard hook).
bool Requested() noexcept {
    return GetEnvironmentVariableW(L"DIRT1VR_DIRECT_START", nullptr, 0) || GetEnvironmentVariableW(L"DIRT1VR_DIRECT_SCAN", nullptr, 0);
}

void Install() noexcept {
    wchar_t text[600]{};
    const bool start = GetEnvironmentVariableW(L"DIRT1VR_DIRECT_START", text, 600) && text[0];
    wchar_t file[MAX_PATH]{};
    const bool scan = !start && GetEnvironmentVariableW(L"DIRT1VR_DIRECT_SCAN", file, MAX_PATH) && file[0];
    if(!start && !scan) return;
    if(start && !ParseTarget(text)) {
        Log("direct start: DIRT1VR_DIRECT_START is not \"discipline|country|track|carclass|car|laps\": off");
        return;
    }
    if(scan) scanFile = file;
    const build::Site* reg = ForBuild(kRegister);
    const build::Site* set = ForBuild(kSet);
    if(!reg || !set || !build::Matches(*reg) || !build::Matches(*set)) {
        Log("direct start: not available for this DiRT.exe");
        return;
    }
    MH_STATUS a = MH_CreateHook(reinterpret_cast<void*>(reg->at), reinterpret_cast<void*>(&HookRegister), reinterpret_cast<void**>(&realRegister));
    if(a == MH_OK) a = MH_EnableHook(reinterpret_cast<void*>(reg->at));
    MH_STATUS b = MH_CreateHook(reinterpret_cast<void*>(set->at), reinterpret_cast<void*>(&HookSet), &realSet);
    if(b == MH_OK) b = MH_EnableHook(reinterpret_cast<void*>(set->at));
    if(a != MH_OK || b != MH_OK || !input::Install()) {
        Log("direct start: hooks failed (%s, %s): off", MH_StatusToString(a), MH_StatusToString(b));
        return;
    }
    input::SetMenuFilters(&MenuState, &MenuData);
    walking = true;
    HookFocus();
    if(HANDLE thread = CreateThread(nullptr, 0, scan ? &Scan : &Start, nullptr, 0, nullptr)) CloseHandle(thread);
    Log(scan ? "direct start: scanning Rally World's lists" : "direct start: on");
}

} // namespace dirt1vr::direct_start
