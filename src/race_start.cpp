#include "common.h"
#include "game_build.h"
#include "race_start.h"
#include <MinHook.h>
#include <intrin.h>
#include <atomic>
#include <cstdio>
#include <cstring>
#include <iterator>
#include <string>

// Direct start: from DiRT's start straight into the Rally World single race the launcher chose,
// set up the way DiRT's own Rally World screen sets one up, with no menu shown and no key pressed.
//
// The sibling mods start their race through the game's own demo or benchmark start (DiRT 2 -demo,
// DiRT 3 -benchmark, GRID -benchmarkAttract). DiRT 1 has none that works: its SkipFrontEnd.xml start
// lost its parameter reader in the retail build. So this does what Rally World does, in DiRT's own
// code and data:
//
// 1. The frontend flow (frontend\main.xml, plain XML that DiRT reads at start) is read from a
//    changed copy in the log folder; the game folder is not touched. These links change:
//      auto_load_profile  success initial1 -> sr_loadcars  (no main menu, Rally World screen or
//                                                          difficulty screen: the single race loads)
//      sr_serviceareahub_waitforload  sr_serviceareahub -> sr_loading (no service area)
//      sr_postracesave_quit, sr_postracesave_retire  sr_openmain_rallyworldmain_dv -> exit_game_pc
//    After the race the flow is DiRT's own again (its service area, then Rally World), except
//    that Exit (retire) in the race's pause menu and Quit on its results screen quit DiRT.
//    The single race's first session is the shakedown (alone on the track); the race against
//    the field is its second, which the direct start sets (see 3.).
// 2. DiRT's "press start" screen asks ControllerManager::StartPressed (0x6BB350) whether a controller
//    pressed Start; until the race loads it is told yes, so the profile loads as after a press.
// 3. When the car loading state starts (LoadCars enter, 0x4ECE40), the "single_race" career gets the
//    launcher's choice, as ScreenRallyWorldPane (0x4D8CE0, its single race branch 0x4D8FE2) does on
//    Enter:
//      career = CareerManager::Career("single_race")          0x6B1E00 thiscall(cm, name)
//      career->vtable[6](1); career->SetChampionship(0)        0x683470
//      the championship's event whose discipline is the chosen one: SetEvent(e)   0x684570
//      event: SetRace(0) 0x683590, ...SetSession(0) 0x683790
//      the race's session group on the chosen track: SetSessionGroup(g)   0x683880, its
//      sessions' laps (+0x18 of session 0's config = 5, session 1's = the laps)
//      the group's current session = 1, the race (0x684010; 0 is the shakedown)
//      CareerManager::SetCurrentCareer("single_race")           0x6BC3F0
//      race setup +0x10 = the vehicle (car and livery) id; the career's +0x24 = the same id
//
// 4. The difficulty (DIRT1VR_DIRECT_DIFFICULTY, the database's difficulty id: 1 Rookie, 2 Clubman,
//    3 Amateur, 4 Pro-Am, 5 Pro) is set as the difficulty screen DiRT skips sets it (0x4B1390): the
//    frontend's "difficulty" and CareerManager::SetDifficulty(career, id) (0x5A6790: the field's AI
//    and the damage for that difficulty). Unset: the career's own, as before.
// 5. The gearbox (DIRT1VR_DIRECT_GEARBOX=auto|manual) for this race only: the race's player car
//    asks the profile's settings for "transmission" (0x541406, Settings::Find 0x71EBF0) and gets a
//    copy with the chosen value; the profile itself is not changed.
//
//   DIRT1VR_DIRECT_START="discipline|country|track|carclass|car|laps": database names (cmr6db_...);
//   DIRT1VR_DIRECT_IDS="discipline|track[,track]|vehicle": their ids in database\cmr6game.bin (the
//   launcher looks them up; the vehicle row is a car in one livery).
// Nothing is changed when a site's bytes differ (another DiRT.exe), main.xml is not the known text,
// or the choice is not in DiRT's single race career: DiRT then starts at its menus as usual.
namespace dirt1vr::race_start {
namespace {

constexpr build::Site kLoadCarsEnter[build::Count] = {{0x4ECE40, "56 57 8b f9 8b 47 04 8b 48 1c 6a 00 68 24 db b9"}};
// ControllerManager::StartPressed(dt, flag) thiscall ret 8: whether a controller pressed Start (and
// which: +0x80), asked by the title screens (the legal screen's "press start" 0x49AB50, the press
// start screen 0x4CD571).
constexpr build::Site kStartPressed[build::Count] = {{0x6BB350, "f3 0f 10 44 24 04 53 55 56 8b f1 f3 0f 58 86 a8"}};
constexpr uintptr_t kFromLegal = 0x49AB55, kFromPressStart = 0x4CD576;
constexpr build::Site kSetCareer[build::Count] = {{0x6BC3F0, "8b 44 24 04 56 50 8b f1 e8 03 5a ff ff 89 46 2c"}};
// Thiscall helpers of neRacing::career (each checks its index and returns 0 when out of range).
constexpr uintptr_t kGet = 0x4552F0;          // FrontendData::Get(store, name, 0) ret 8
constexpr uintptr_t kCareerByName = 0x6B1E00; // CareerManager::Career(name) ret 4
constexpr uintptr_t kCareerManagerName = 0xB9DB24, kRaceSetupName = 0xB9C604; // char[] names of the frontend data
constexpr uintptr_t kChampionshipAt = 0x6834C0, kSetChampionship = 0x683470, kCurrentChampionship = 0x683550;
constexpr uintptr_t kEventCount = 0x684550, kEventAt = 0x6845E0, kSetEvent = 0x684570;
constexpr uintptr_t kSetRace = 0x683590, kRaceAt = 0x6835E0, kSetSession = 0x683790, kSessionAt = 0x6837E0;
constexpr uintptr_t kDiscipline = 0x683900; // (race, session 0): its discipline row
constexpr uintptr_t kCurrentRace = 0x6A3C00, kGroupCount = 0x683860, kGroupAt = 0x6838D0, kSetGroup = 0x683880;
constexpr uintptr_t kTrack = 0x684090;      // (group): its track row
constexpr uintptr_t kGroupSession = 0x684060, kSessionConfig = 0x6839F0;
constexpr uintptr_t kSetGroupSession = 0x684010; // (group, i): the group's current session (+0x10)
constexpr uintptr_t kCurrentCareer = 0x683850;
constexpr uintptr_t kSetDifficulty = 0x5A6790;   // CareerManager::SetDifficulty(career, id) ret 8
constexpr uintptr_t kProfileGroupName = 0xB9C5B0; // char[]: the frontend group with "difficulty"
// Settings::Find(name) thiscall ret 4: an entry of the profile's settings (+0x40: name, +0x48 value);
// the player car's setup asks it for "transmission" (value 0: automatic, else manual).
constexpr build::Site kFindSetting[build::Count] = {{0x71EBF0, "53 56 57 8b f9 8b 77 24 3b 77 28 74 1f 8b 5c 24"}};
constexpr uintptr_t kFromCarSetup = 0x541410;

using Fn0 = void*(__fastcall*)(void*, void*);
using Fn1 = void*(__fastcall*)(void*, void*, uintptr_t);
using Fn2 = void*(__fastcall*)(void*, void*, uintptr_t, uintptr_t);
void* Call(uintptr_t at, void* self) { return reinterpret_cast<Fn0>(at)(self, nullptr); }
void* Call(uintptr_t at, void* self, uintptr_t a) { return reinterpret_cast<Fn1>(at)(self, nullptr, a); }
void* Call(uintptr_t at, void* self, uintptr_t a, uintptr_t b) { return reinterpret_cast<Fn2>(at)(self, nullptr, a, b); }
int Int(uintptr_t at, void* self) { return int(reinterpret_cast<uintptr_t>(Call(at, self))); }

std::string target[5]; // discipline, country, track, car class, car (database names, for the log)
int laps = 3;
int difficulty = 0;  // 1-5 (database id), 0: the career's own
int gearbox = -1;    // 0 automatic, 1 manual, -1: the profile's own
int disciplineId = -1, vehicle = -1;
int trackIds[8]{};      // the track's database ids (a name can have more than one row)
int trackIdCount = 0;
std::atomic<bool> armed{false};  // a start is asked for and main.xml was served changed
std::atomic<bool> done{false};
void* careerManager{};

using StartPressedFn = bool(__fastcall*)(void* controllers, void* edx, float dt, int flag);
StartPressedFn realStartPressed{};
std::atomic<int> titleAnswers{0};

using EnterFn = void(__fastcall*)(void* state, void* edx, void* a);
EnterFn realLoadCarsEnter{};
using SetCareerFn = void(__fastcall*)(void* cm, void* edx, const char* name);
SetCareerFn realSetCareer{};

// DiRT's database row's id at `offset` (-1 when unreadable): what Rally World's screen compares
// (the discipline row's +4, the track row's +0x64).
int RowId(const void* row, int offset) {
    if(!row) return -1;
    __try {
        return *reinterpret_cast<const int*>(static_cast<const BYTE*>(row) + offset);
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return -1;
    }
}
bool IsTrack(int id) {
    for(int i = 0; i < trackIdCount; ++i)
        if(trackIds[i] == id) return true;
    return false;
}
// The row's text fields, for the log: "+off=text ...".
void RowTextInto(const void* row, char* out, size_t size) {
    out[0] = 0;
    __try {
        const uintptr_t* p = static_cast<const uintptr_t*>(row);
        char item[160];
        for(int i = 0; i < 40; ++i) {
            const char* s = reinterpret_cast<const char*>(p[i]);
            if(uintptr_t(s) >= 0x10000 && !IsBadReadPtr(s, 4) && !IsBadStringPtrA(s, 96) && s[0] >= 'A' && s[0] <= 'z')
                sprintf_s(item, "+%x=%.80s ", i * 4, s);
            else if(p[i] < 0x10000)
                sprintf_s(item, "+%x=%u ", i * 4, unsigned(p[i]));
            else
                continue;
            strcat_s(out, size, item);
        }
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        strcat_s(out, size, "(unreadable)");
    }
}
std::string RowText(const void* row) {
    if(!row) return "(none)";
    char text[4096];
    RowTextInto(row, text, sizeof text);
    return text;
}

void* Championship(void* career) { return Call(kChampionshipAt, career, 0); }
void* Event(void* career, int e) { return Call(kEventAt, Championship(career), uintptr_t(e)); }
void* Race(void* career, int e) { return Call(kSessionAt, Call(kRaceAt, Event(career, e), 0), 0); }

// The championship event of the chosen discipline and its session group on the chosen track
// (-1 when there is none); logs what it saw when it finds nothing.
bool Find(void* career, int& eventIndex, int& groupIndex) {
    eventIndex = groupIndex = -1;
    void* championship = Championship(career);
    const int events = championship ? Int(kEventCount, championship) : 0;
    for(int e = 0; e < events && eventIndex < 0; ++e) {
        void* race = Race(career, e);
        void* discipline = race ? Call(kDiscipline, race) : nullptr;
        if(RowId(discipline, 4) == disciplineId) eventIndex = e;
    }
    if(eventIndex < 0) {
        Log("race start: no event for %s (%d) in the single race career (%d events)", target[0].c_str(), disciplineId, events);
        for(int e = 0; e < events && e < 12; ++e) {
            void* race = Race(career, e);
            Log("race start:   event %d discipline %d: %s", e, RowId(race ? Call(kDiscipline, race) : nullptr, 4), RowText(race ? Call(kDiscipline, race) : nullptr).c_str());
        }
        return false;
    }
    void* race = Race(career, eventIndex);
    const int groups = race ? Int(kGroupCount, race) : 0;
    for(int g = 0; g < groups && groupIndex < 0; ++g)
        if(IsTrack(RowId(Call(kTrack, Call(kGroupAt, race, uintptr_t(g))), 0x64))) groupIndex = g;
    if(groupIndex < 0) {
        Log("race start: no %s (%d) in %s (%d tracks)", target[2].c_str(), trackIds[0], target[0].c_str(), groups);
        for(int g = 0; g < groups && g < 40; ++g)
            Log("race start:   track %d id %d: %s", g, RowId(Call(kTrack, Call(kGroupAt, race, uintptr_t(g))), 0x64),
                RowText(Call(kTrack, Call(kGroupAt, race, uintptr_t(g)))).c_str());
        return false;
    }
    return true;
}

// What ScreenRallyWorldPane does on Enter for a single race, with the launcher's choice.
bool Apply(void* store) {
    using GetFn = void*(__fastcall*)(void* store, void* edx, const char* name, int flag);
    const auto get = reinterpret_cast<GetFn>(kGet);
    void* cm = get(store, nullptr, reinterpret_cast<const char*>(kCareerManagerName), 0);
    void* setup = get(store, nullptr, reinterpret_cast<const char*>(kRaceSetupName), 0);
    void* career = cm ? Call(kCareerByName, cm, uintptr_t("single_race")) : nullptr;
    if(!cm || !setup || !career) {
        Log("race start: DiRT's career data is missing (manager %p, setup %p, single race %p)", cm, setup, career);
        return false;
    }
    // the reset the screen starts with, then championship 0 (the single race career has one)
    using ResetFn = void(__fastcall*)(void* career, void* edx, int);
    reinterpret_cast<ResetFn>((*reinterpret_cast<void***>(career))[6])(career, nullptr, 1);
    Call(kSetChampionship, career, 0);
    int e = -1, g = -1;
    if(!Find(career, e, g)) return false;
    Call(kSetEvent, Championship(career), uintptr_t(e));
    Call(kSetRace, Event(career, e), 0);
    Call(kSetSession, Call(kRaceAt, Event(career, e), 0), 0);
    void* race = Race(career, e);
    Call(kSetGroup, race, uintptr_t(g));
    void* group = Call(kGroupAt, race, uintptr_t(g));
    if(BYTE* config = static_cast<BYTE*>(Call(kSessionConfig, Call(kGroupSession, group, 0)))) *reinterpret_cast<int*>(config + 0x18) = 5;
    if(BYTE* config = static_cast<BYTE*>(Call(kSessionConfig, Call(kGroupSession, group, 1)))) *reinterpret_cast<int*>(config + 0x18) = laps;
    // The group's first session is the shakedown (the service area's practice, alone on the track);
    // the race against the field is the second. DiRT goes from its service area to the session the
    // group has: set the race, as choosing Race there does after the shakedown.
    const int sessions = group ? *reinterpret_cast<int*>(static_cast<BYTE*>(group) + 0x1C) : 0;
    if(sessions >= 2) Call(kSetGroupSession, group, 1);
    using SetCareer = void(__fastcall*)(void* cm, void* edx, const char* name);
    reinterpret_cast<SetCareer>(kSetCareer[0].at)(cm, nullptr, "single_race");
    *reinterpret_cast<int*>(static_cast<BYTE*>(setup) + 0x10) = vehicle;
    if(BYTE* current = static_cast<BYTE*>(Call(kCurrentCareer, cm))) *reinterpret_cast<int*>(current + 0x24) = vehicle;
    if(difficulty >= 1 && difficulty <= 5) {
        using ItemFn = void*(__fastcall*)(void* store, void* edx, const char* group, const char* name);
        void* item = reinterpret_cast<ItemFn>(kGet)(store, nullptr, reinterpret_cast<const char*>(kProfileGroupName), "difficulty");
        int before = -1;
        if(item) {
            void** vt = *reinterpret_cast<void***>(item);
            before = reinterpret_cast<int(__fastcall*)(void*, void*)>(vt[5])(item, nullptr);
            reinterpret_cast<void(__fastcall*)(void*, void*, int)>(vt[6])(item, nullptr, difficulty);
        }
        if(void* current = Call(kCurrentCareer, cm)) Call(kSetDifficulty, cm, uintptr_t(current), uintptr_t(difficulty));
        Log("race start: difficulty %d (the frontend's was %d)", difficulty, before);
    }
    Log("race start: %s, %s (event %d, track %d, session %d of %d), vehicle %d, %d laps: loading", target[0].c_str(), target[2].c_str(), e, g,
        sessions >= 2 ? 2 : 1, sessions, vehicle, laps);
    return true;
}

void __fastcall HookLoadCarsEnter(void* state, void* edx, void* a) {
    if(armed && !done.exchange(true)) {
        bool ok = false;
        __try {
            void* store = *reinterpret_cast<void**>(*reinterpret_cast<BYTE**>(static_cast<BYTE*>(state) + 4) + 0x1C);
            ok = Apply(store);
        } __except(EXCEPTION_EXECUTE_HANDLER) {
            Log("race start: exception %08lx while setting up the race", GetExceptionCode());
        }
        if(!ok) Log("race start: the race could not be set up; DiRT loads its single race as it is");
        LogFlush();
    }
    realLoadCarsEnter(state, edx, a);
}

// The race's player car asks for the profile's gearbox: a copy with the launcher's choice.
using FindSettingFn = BYTE*(__fastcall*)(void* settings, void* edx, const char* name);
FindSettingFn realFindSetting{};
alignas(8) BYTE gearboxEntry[0xD8 - 0x40]{};
BYTE* __fastcall HookFindSetting(void* settings, void* edx, const char* name) {
    BYTE* entry = realFindSetting(settings, edx, name);
    if(gearbox < 0 || uintptr_t(_ReturnAddress()) != kFromCarSetup || !entry || strcmp(name, "transmission") != 0) return entry;
    memcpy(gearboxEntry, entry, sizeof gearboxEntry);
    const int own = *reinterpret_cast<const int*>(entry + 8);
    *reinterpret_cast<int*>(gearboxEntry + 8) = gearbox;
    static int logged = 0;
    if(logged++ < 2) Log("race start: gearbox %s for this race (the profile's: %s)", gearbox ? "manual" : "automatic", own ? "manual" : "automatic");
    return gearboxEntry;
}

// DiRT's title screens wait for Start: the legal screen, then "press start", which takes the
// controller that pressed it as the player's and loads the profile. While the race start is on
// its way, they are told yes; the controller is DiRT's current one (as when Enter is pressed on
// the keyboard). The player's own Start still works as ever.
bool __fastcall HookStartPressed(void* controllers, void* edx, float dt, int flag) {
    const bool pressed = realStartPressed(controllers, edx, dt, flag);
    const uintptr_t from = uintptr_t(_ReturnAddress());
    if(pressed || !armed || done || (from != kFromLegal && from != kFromPressStart)) return pressed;
    const int n = ++titleAnswers;
    if(n <= 2)
        Log("race start: %s: Start (controller %d)", from == kFromLegal ? "DiRT's legal screen" : "DiRT's press start screen",
            *reinterpret_cast<const int*>(static_cast<const BYTE*>(controllers) + 0x80));
    return true;
}

// At game start DiRT selects its main career: the career manager, for checking the choice
// before main.xml is served changed.
void __fastcall HookSetCareer(void* cm, void* edx, const char* name) {
    careerManager = cm;
    realSetCareer(cm, edx, name);
}

// --- frontend\main.xml, served changed

bool ReplaceOnce(std::string& text, const char* after, const char* from, const char* to) {
    const size_t anchor = text.find(after);
    if(anchor == std::string::npos || text.find(after, anchor + 1) != std::string::npos) return false;
    const size_t at = text.find(from, anchor);
    if(at == std::string::npos || at - anchor > 400) return false;
    text.replace(at, strlen(from), to);
    return true;
}
struct Edit {
    const char* after; // a text found once in the file
    const char* from;  // the first text after it (within 400 bytes) ...
    const char* to;    // ... becomes this
};
constexpr Edit kMainEdits[] = {
    {"<node id=\"auto_load_profile\" >", "<link id=\"success\" node=\"initial1\"", "<link id=\"success\" node=\"sr_loadcars\""},
    {"<node id=\"sr_serviceareahub_waitforload\"", "<link node=\"sr_serviceareahub\" type=\"volatile\"", "<link node=\"sr_loading\" type=\"oneway\""},
    // Quit (the pause menu's, or the results screen's) quits DiRT after its usual profile save,
    // through its own shut down state (exit_game_pc, the main menu's Exit Game), instead of going
    // back to Rally World: a direct start has no menus to go back to.
    {"<node id=\"sr_postracesave_quit\"", "<link id=\"success\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"success\" node=\"exit_game_pc\""},
    {"<node id=\"sr_postracesave_quit\"", "<link id=\"canceled\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"canceled\" node=\"exit_game_pc\""},
    {"<node id=\"sr_postracesave_quit\"", "<link id=\"failed\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"failed\" node=\"exit_game_pc\""},
    {"<node id=\"sr_postracesave_quit\"", "<link id=\"skipped\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"skipped\" node=\"exit_game_pc\""},
    // The pause menu's Exit in a race asks "Retire?" and, on Yes, retires (sr_postracesave_retire):
    // that quits DiRT too.
    {"<node id=\"sr_postracesave_retire\"", "<link id=\"success\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"success\" node=\"exit_game_pc\""},
    {"<node id=\"sr_postracesave_retire\"", "<link id=\"canceled\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"canceled\" node=\"exit_game_pc\""},
    {"<node id=\"sr_postracesave_retire\"", "<link id=\"failed\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"failed\" node=\"exit_game_pc\""},
    {"<node id=\"sr_postracesave_retire\"", "<link id=\"skipped\" node=\"sr_openmain_rallyworldmain_dv\"", "<link id=\"skipped\" node=\"exit_game_pc\""},
};
struct Served {
    const wchar_t* name; // under the game folder
    const Edit* edits;
    size_t count;
    std::wstring copy;   // the changed copy in the log folder
};
Served served[] = {
    {L"frontend\\main.xml", kMainEdits, std::size(kMainEdits), {}},
};
bool WriteChanged(Served& file) {
    wchar_t exe[MAX_PATH]{};
    GetModuleFileNameW(nullptr, exe, MAX_PATH);
    std::wstring path = exe;
    path = path.substr(0, path.find_last_of(L"\\/") + 1) + file.name;
    FILE* f{};
    if(_wfopen_s(&f, path.c_str(), L"rb") || !f) {
        Log("race start: %ls not readable", path.c_str());
        return false;
    }
    std::string text;
    char buffer[65536];
    for(size_t n; (n = fread(buffer, 1, sizeof buffer, f)) > 0;) text.append(buffer, n);
    fclose(f);
    for(size_t i = 0; i < file.count; ++i)
        if(!ReplaceOnce(text, file.edits[i].after, file.edits[i].from, file.edits[i].to)) {
            Log("race start: %ls is not the text this start knows: DiRT starts at its menus", file.name);
            return false;
        }
    const wchar_t* dir = GetConfig().logDir;
    const wchar_t* leaf = wcsrchr(file.name, L'\\');
    file.copy = std::wstring(dir[0] ? dir : L".") + L"\\direct-start-" + (leaf ? leaf + 1 : file.name);
    if(_wfopen_s(&f, file.copy.c_str(), L"wb") || !f) {
        Log("race start: %ls not writable", file.copy.c_str());
        return false;
    }
    const bool written = fwrite(text.data(), 1, text.size(), f) == text.size();
    fclose(f);
    return written;
}

bool EndsWith(const wchar_t* path, const wchar_t* tail) {
    const size_t n = path ? wcslen(path) : 0, t = wcslen(tail);
    if(n < t) return false;
    for(size_t i = 0; i < t; ++i) {
        wchar_t c = path[n - t + i];
        if(c == L'/') c = L'\\';
        if(towlower(c) != towlower(tail[i])) return false;
    }
    return n == t || path[n - t - 1] == L'\\' || path[n - t - 1] == L'/';
}
// The changed copy for one of the served files (null for any other file).
const wchar_t* ChangedCopy(const wchar_t* path) {
    for(Served& file : served)
        if(!file.copy.empty() && EndsWith(path, file.name)) return file.copy.c_str();
    return nullptr;
}

using CreateFileWFn = HANDLE(WINAPI*)(LPCWSTR, DWORD, DWORD, LPSECURITY_ATTRIBUTES, DWORD, DWORD, HANDLE);
using CreateFileAFn = HANDLE(WINAPI*)(LPCSTR, DWORD, DWORD, LPSECURITY_ATTRIBUTES, DWORD, DWORD, HANDLE);
CreateFileWFn realCreateFileW{};
CreateFileAFn realCreateFileA{};
std::atomic<int> servedCount{0};

// main.xml from our copy, once the choice is checked against DiRT's careers (when they exist yet).
bool Serve() {
    if(!armed) return false;
    if(careerManager) {
        __try {
            void* career = Call(kCareerByName, careerManager, uintptr_t("single_race"));
            int e, g;
            if(career && !Find(career, e, g)) {
                Log("race start: %s / %s is not in DiRT's single race career: DiRT starts at its menus", target[0].c_str(), target[2].c_str());
                armed = false;
                return false;
            }
        } __except(EXCEPTION_EXECUTE_HANDLER) {
        }
    }
    if(servedCount++ < 4) Log("race start: DiRT reads its frontend flow from the changed copy (straight to the race)");
    return true;
}
HANDLE WINAPI HookCreateFileW(LPCWSTR name, DWORD access, DWORD share, LPSECURITY_ATTRIBUTES sa, DWORD disposition, DWORD flags, HANDLE templ) {
    if(const wchar_t* copy = ChangedCopy(name); copy && Serve()) name = copy;
    return realCreateFileW(name, access, share, sa, disposition, flags, templ);
}
HANDLE WINAPI HookCreateFileA(LPCSTR name, DWORD access, DWORD share, LPSECURITY_ATTRIBUTES sa, DWORD disposition, DWORD flags, HANDLE templ) {
    if(name) {
        wchar_t wide[MAX_PATH]{};
        MultiByteToWideChar(CP_ACP, 0, name, -1, wide, MAX_PATH - 1);
        if(const wchar_t* copy = ChangedCopy(wide); copy && Serve()) return realCreateFileW(copy, access, share, sa, disposition, flags, templ);
    }
    return realCreateFileA(name, access, share, sa, disposition, flags, templ);
}

bool Parse(const wchar_t* text) {
    char narrow[600]{};
    WideCharToMultiByte(CP_UTF8, 0, text, -1, narrow, sizeof narrow - 1, nullptr, nullptr);
    std::string fields[6];
    int n = 0;
    for(const char* p = narrow; *p && n < 6; ++n) {
        const char* bar = strchr(p, '|');
        fields[n] = bar ? std::string(p, bar) : std::string(p);
        p = bar ? bar + 1 : p + strlen(p);
    }
    if(n < 6) return false;
    for(int i = 0; i < 5; ++i) {
        if(fields[i].empty() || fields[i].size() > 120) return false;
        target[i] = fields[i];
    }
    laps = atoi(fields[5].c_str());
    return laps >= 1 && laps <= 5;
}

template <class F> MH_STATUS Hook(void* at, F* hook, F** real) {
    MH_STATUS s = MH_CreateHook(at, reinterpret_cast<void*>(hook), reinterpret_cast<void**>(real));
    return s == MH_OK ? MH_EnableHook(at) : s;
}

} // namespace

bool Requested() noexcept { return GetEnvironmentVariableW(L"DIRT1VR_DIRECT_START", nullptr, 0) != 0; }

void Install() noexcept {
    wchar_t text[600]{};
    if(!GetEnvironmentVariableW(L"DIRT1VR_DIRECT_START", text, 600) || !text[0]) return;
    if(!Parse(text)) {
        Log("race start: DIRT1VR_DIRECT_START is not \"discipline|country|track|carclass|car|laps\": DiRT starts at its menus");
        return;
    }
    wchar_t ids[200]{};
    if(GetEnvironmentVariableW(L"DIRT1VR_DIRECT_IDS", ids, 200)) {
        // "discipline|track[,track...]|vehicle"
        wchar_t* next{};
        const wchar_t* d = wcstok_s(ids, L"|", &next);
        wchar_t* t = wcstok_s(nullptr, L"|", &next);
        const wchar_t* v = wcstok_s(nullptr, L"|", &next);
        if(d && t && v) {
            disciplineId = _wtoi(d);
            vehicle = _wtoi(v);
            wchar_t* inner{};
            for(const wchar_t* one = wcstok_s(t, L",", &inner); one && trackIdCount < 8; one = wcstok_s(nullptr, L",", &inner))
                trackIds[trackIdCount++] = _wtoi(one);
        }
    }
    if(disciplineId <= 0 || vehicle <= 0 || trackIdCount == 0) {
        Log("race start: DIRT1VR_DIRECT_IDS is not \"discipline|track[,track]|vehicle\": DiRT starts at its menus");
        return;
    }
    const build::Site* enter = ForBuild(kLoadCarsEnter);
    const build::Site* setCareer = ForBuild(kSetCareer);
    const build::Site* start = ForBuild(kStartPressed);
    if(!enter || !setCareer || !start || !build::Matches(*enter) || !build::Matches(*setCareer) || !build::Matches(*start)) {
        Log("race start: not available for this DiRT.exe: DiRT starts at its menus");
        return;
    }
    for(Served& file : served) {
        if(!WriteChanged(file)) return;
    }
    HMODULE kernel = GetModuleHandleW(L"kernel32.dll");
    const MH_STATUS a = Hook(reinterpret_cast<void*>(enter->at), &HookLoadCarsEnter, &realLoadCarsEnter);
    const MH_STATUS b = Hook(reinterpret_cast<void*>(setCareer->at), &HookSetCareer, &realSetCareer);
    const MH_STATUS c = Hook(reinterpret_cast<void*>(GetProcAddress(kernel, "CreateFileW")), &HookCreateFileW, &realCreateFileW);
    const MH_STATUS d = Hook(reinterpret_cast<void*>(GetProcAddress(kernel, "CreateFileA")), &HookCreateFileA, &realCreateFileA);
    const MH_STATUS e = Hook(reinterpret_cast<void*>(start->at), &HookStartPressed, &realStartPressed);
    if(a != MH_OK || b != MH_OK || c != MH_OK || d != MH_OK || e != MH_OK) {
        Log("race start: hooks failed (%s, %s, %s, %s, %s): DiRT starts at its menus", MH_StatusToString(a), MH_StatusToString(b),
            MH_StatusToString(c), MH_StatusToString(d), MH_StatusToString(e));
        return;
    }
    wchar_t option[32]{};
    if(GetEnvironmentVariableW(L"DIRT1VR_DIRECT_DIFFICULTY", option, 32)) {
        difficulty = _wtoi(option);
        if(difficulty < 1 || difficulty > 5) difficulty = 0;
    }
    if(GetEnvironmentVariableW(L"DIRT1VR_DIRECT_GEARBOX", option, 32))
        gearbox = _wcsicmp(option, L"auto") == 0 ? 0 : _wcsicmp(option, L"manual") == 0 ? 1 : -1;
    if(gearbox >= 0) {
        const build::Site* find = ForBuild(kFindSetting);
        if(!find || !build::Matches(*find) || Hook(reinterpret_cast<void*>(find->at), &HookFindSetting, &realFindSetting) != MH_OK) {
            Log("race start: the gearbox choice is not available for this DiRT.exe (the profile's is used)");
            gearbox = -1;
        }
    }
    armed = true;
    Log("race start: on: %s, %s, %s, %s, %s, %d laps (discipline %d, track %d, vehicle %d)", target[0].c_str(), target[1].c_str(), target[2].c_str(),
        target[3].c_str(), target[4].c_str(), laps, disciplineId, trackIds[0], vehicle);
    if(difficulty || gearbox >= 0)
        Log("race start: difficulty %d (0: the career's), gearbox %s", difficulty, gearbox < 0 ? "the profile's" : gearbox ? "manual" : "automatic");
}

} // namespace dirt1vr::race_start
