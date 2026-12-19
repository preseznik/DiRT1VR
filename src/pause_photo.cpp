#include "common.h"
#include "game_build.h"
#include "file_redirect.h"
#include "photo_mode.h"
#include <MinHook.h>
#include <cstring>
#include <iterator>
#include <string>

// Photo Mode in DiRT's pause menu, a row between Continue and Reset to track (only when Photo Mode
// is on). The game folder is not changed; DiRT reads changed copies (file_redirect also reports
// their sizes, which DiRT asks for before it reads a file):
// - frontend\fePersistentDatabase.pssg: the pause menu pane (ROOTNODE "pause_main_menu_pane") has
//   five button places, NODEs "button/pause_menu_button=main1..5" 34 units apart; the copy has a
//   sixth, main6, in main2's place, and main2..5 one step lower (the pane has room for it).
// - frontend\states.xml: the pause menu screen (screen_pausemain "main_menu") gets the row main6,
//   second in its item flow. The game's rows keep their ids: DiRT's pause menu code changes some
//   of them by id (main2, main3, main5).
// The row's text comes from DiRT's string lookup (language data, 0x8AD2F0). Choosing it: the row's
// link (select_simple's GetLink, 0x46EF20) asks Photo Mode to start and is emptied, so the pause
// menu stays as it is underneath. Esc, B or Start in Photo Mode come back to it.
namespace dirt1vr::pause_photo {
namespace {

// The row borrows two text ids that every language has and nothing in the game shows (its text is
// answered here), and Continue's link, "race", one DiRT's menu flow knows. The header id also tells
// the row apart when it is chosen.
constexpr char kHeader[] = "pausemenu_main_retire";
constexpr char kHelp[] = "pausemenu_game_helptext_helper_actioncamera";
constexpr char kLink[] = "race";

uint32_t Be(const std::string& s, size_t at) {
    const auto* p = reinterpret_cast<const unsigned char*>(s.data() + at);
    return uint32_t(p[0]) << 24 | uint32_t(p[1]) << 16 | uint32_t(p[2]) << 8 | p[3];
}
void PutBe(std::string& s, size_t at, uint32_t v) {
    for(int i = 0; i < 4; ++i) s[at + i] = char(v >> (24 - 8 * i));
}

// The y of a button place: its NODE's TRANSFORM (16 big-endian floats, data size 68), the
// translation's y in the 14th, right after the NODE's attributes (its name twice).
size_t YOf(const std::string& data, size_t name) {
    const size_t transform = data.find(std::string("\0\0\0\x44", 4), name);
    if(transform == std::string::npos || transform - name > 120) return std::string::npos;
    const size_t y = transform + 4 + 4 + 13 * 4;
    return y + 4 <= data.size() ? y : std::string::npos;
}
float GetF(const std::string& data, size_t at) {
    const uint32_t bits = Be(data, at);
    float value;
    memcpy(&value, &bits, 4);
    return value;
}
void PutF(std::string& data, size_t at, float value) {
    uint32_t bits;
    memcpy(&bits, &value, 4);
    PutBe(data, at, bits);
}

// A sixth button place in the pause menu pane, second from the top: main2..main5 move one step
// down to make room (DiRT's pause menu code knows its rows by id, so they keep theirs).
bool ChangePssg(std::string& data) {
    if(data.size() < 16 || data.compare(0, 4, "PSSG") != 0) return false;
    const std::string five = "button/pause_menu_button=main5";
    if(data.find("button/pause_menu_button=main6") != std::string::npos) return false;
    // The NODE chunk of main5: [node id][size][attribute size][attributes...][children]. Its
    // attributes hold the name twice (id and nickname); the chunk starts before the first.
    const size_t name = data.find(five);
    if(name == std::string::npos || data.find(five, name + five.size() + 40) != std::string::npos) return false;
    const size_t pane = data.rfind("pause_main_menu_pane", name);
    if(pane == std::string::npos || name - pane > 4000) return false;
    // The chunks that hold it, from the file's top: after the schema (node and attribute names),
    // each chunk is [type][size][attribute size][attributes][children or data].
    size_t at = 16;
    const uint32_t nodeTypes = Be(data, 12);
    for(uint32_t i = 0; i < nodeTypes && at + 8 <= data.size(); ++i) {
        at += 8 + Be(data, at + 4);
        const uint32_t attributes = Be(data, at);
        at += 4;
        for(uint32_t j = 0; j < attributes && at + 8 <= data.size(); ++j) at += 8 + Be(data, at + 4);
    }
    size_t parents[16]{};
    int depth = 0;
    size_t node = std::string::npos;
    while(at + 12 <= data.size()) {
        const size_t end = at + 8 + Be(data, at + 4);
        if(end > data.size()) return false;
        if(name < at || name >= end) {
            at = end;
            continue;
        }
        const size_t children = at + 12 + Be(data, at + 8);
        if(name < children) { // the name is one of this chunk's attributes: main5's NODE
            node = at;
            break;
        }
        if(depth == int(std::size(parents))) return false;
        parents[depth++] = at;
        at = children;
    }
    if(node == std::string::npos || depth < 2) return false;
    const uint32_t nodeSize = Be(data, node + 4);
    std::string copy = data.substr(node, 8 + nodeSize);
    for(size_t c = 0; (c = copy.find(five, c)) != std::string::npos; c += five.size()) copy[c + five.size() - 1] = '6';
    // Places: main2 at -44, then 34 apart; the new one takes main2's, the others one step down.
    size_t ys[6]{};
    for(int n = 2; n <= 5; ++n) {
        const std::string button = "button/pause_menu_button=main" + std::to_string(n);
        const size_t place = data.find(button, pane);
        if(place == std::string::npos || place > name + 2000 || (ys[n] = YOf(data, place)) == std::string::npos) return false;
    }
    const float top = GetF(data, ys[2]);
    if(top > -20.0f || top < -80.0f) return false; // main2 sits at -44
    for(int n = 2; n <= 5; ++n) {
        const float y = GetF(data, ys[n]);
        if(y > -20.0f || y < -200.0f) return false;
        PutF(data, ys[n], y - 34.0f);
    }
    const size_t y = YOf(copy, 0);
    if(y == std::string::npos) return false;
    PutF(copy, y, top);
    const uint32_t grow = uint32_t(copy.size());
    const size_t insertAt = node + 8 + nodeSize;
    for(int i = 0; i < depth; ++i) PutBe(data, parents[i] + 4, Be(data, parents[i] + 4) + grow);
    data.insert(insertAt, copy);
    PutBe(data, 4, Be(data, 4) + grow);
    return true;
}

// The pause menu's rows: Continue, Photo Mode, then the game's own; their places in order.
bool ChangeStates(std::string& text) {
    const size_t screen = text.find("<screen_pausemain id=\"main_menu\"");
    if(screen == std::string::npos) return false;
    const size_t end = text.find("</screen_pausemain>", screen);
    if(end == std::string::npos) return false;
    std::string block = text.substr(screen, end - screen);
    if(block.find("pane_0.main6") != std::string::npos || block.find("pane_0.main5") == std::string::npos) return false;
    const size_t flow = block.find("pane_0.main1");
    const size_t row = block.find("<select_simple id=\"pane_0.main1\"");
    if(flow == std::string::npos || row == std::string::npos || flow > row) return false;
    const size_t rowEnd = block.find('\n', row);
    if(rowEnd == std::string::npos) return false;
    const std::string eol = text.find("\r\n") != std::string::npos ? "\r\n" : "\n";
    const std::string header = kHeader, help = kHelp;
    block.insert(rowEnd + 1, "\t<select_simple id=\"pane_0.main6\" header=\"" + header + "\" help_info=\"" + help +
                                 "\" link=\"" + kLink + "\" />" + eol);
    block.insert(flow + 12, eol + "\t\t\tpane_0.main6");
    text.replace(screen, end - screen, block);
    return true;
}

// select_simple's link (thiscall, out: char[32]).
using GetLinkFn = void*(__fastcall*)(void*, void*, char*);
GetLinkFn realGetLink{};
void* __fastcall HookGetLink(void* self, void* edx, char* out) {
    void* result = realGetLink(self, edx, out);
    // select_simple: the header id at +0x78 (char[64]).
    if(out && !strcmp(static_cast<const char*>(self) + 0x78, kHeader)) {
        Log("pause menu: Photo Mode chosen");
        photo::EnterFromMenu();
        out[0] = 0; // nowhere: the pause menu stays
    }
    return result;
}

// DiRT's string lookup (thiscall, by id): our row's text.
using LookupFn = const char*(__fastcall*)(void*, void*, const char*);
LookupFn realLookup{};
const char* __fastcall HookLookup(void* self, void* edx, const char* id) {
    if(id && id[0] == 'p') {
        if(!strcmp(id, kHeader)) return "Photo Mode";
        if(!strcmp(id, kHelp)) return "A free camera in the paused race: take photos";
    }
    return realLookup(self, edx, id);
}


constexpr build::Site kGetLink{0x46EF20, "8b 44 24 04 f3 0f 7e 81 d8 00 00 00"};
constexpr build::Site kLookup{0x8AD2F0, "8b 44 24 04 53 33 db 85 c0 55 8b e9"};

template <class F> MH_STATUS Hook(uintptr_t at, F detour, F* real) {
    void* target = reinterpret_cast<void*>(at);
    MH_STATUS s = MH_CreateHook(target, reinterpret_cast<void*>(detour), reinterpret_cast<void**>(real));
    return s == MH_OK ? MH_EnableHook(target) : s;
}

} // namespace

void Install() noexcept {
    if(!photo::Requested() || !GetHost().supported) return;
    if(!build::Matches(kGetLink) || !build::Matches(kLookup)) {
        Log("pause menu: no Photo Mode row (this DiRT.exe's menu code is not as expected)");
        return;
    }
    const std::wstring pssg = files::WriteChanged(L"frontend\\fePersistentDatabase.pssg", "pause-menu", &ChangePssg);
    if(pssg.empty()) {
        Log("pause menu: no Photo Mode row (the pause menu's layout is not as expected)");
        return;
    }
    const std::wstring states = files::WriteChanged(L"frontend\\states.xml", "pause-menu", &ChangeStates);
    if(states.empty()) {
        Log("pause menu: no Photo Mode row (the pause menu screen is not as expected)");
        return;
    }
    const MH_STATUS a = Hook(kGetLink.at, &HookGetLink, &realGetLink);
    const MH_STATUS b = Hook(kLookup.at, &HookLookup, &realLookup);
    if(a != MH_OK || b != MH_OK || !files::Serve(L"frontend\\fePersistentDatabase.pssg", pssg, nullptr) ||
       !files::Serve(L"frontend\\states.xml", states, nullptr)) {
        Log("pause menu: no Photo Mode row (hooks %s, %s)", MH_StatusToString(a), MH_StatusToString(b));
        return;
    }
    Log("pause menu: a Photo Mode row under Continue");
}

} // namespace dirt1vr::pause_photo
