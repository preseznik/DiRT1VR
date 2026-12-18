#include "common.h"
#include "file_redirect.h"
#include <cstring>
#include <iterator>
#include <string>

// The race HUD's parts left out (DIRT1VR_HUD_HIDE, from the launcher): DiRT's on-screen display
// takes the parts it shows from the layouts in Osd\config.xml ("race", "interior" for the cockpit,
// "race end seq"); DiRT reads a copy without the hidden parts' <interface> lines (the game folder is
// not changed). The pause menu ("fe ingame"), replays and the messages are left as they are.
//   gauges    dialinterface        rev counter, speed and gear
//   map       minimapinterface     the track map
//   times     timerinterface       time, lap and position (TIME, LAP, POS) and splits
//   raceid    raceidinterface      DiRT's race ID panel
//   progress  progressbarinterface the stage progress bar
//   pacenotes codriverinterface    the co-driver's pace note arrows
//   damage    damageinterface      the damage display
//   arrows    proximityinterface   the arrows for cars beside and behind you
namespace dirt1vr::osd_parts {
namespace {

struct Part {
    const char* name;
    const char* interfaceName;
};
constexpr Part kParts[] = {
    {"gauges", "dialinterface"},       {"map", "minimapinterface"},           {"raceid", "raceidinterface"},
    {"times", "timerinterface"},       {"progress", "progressbarinterface"}, {"pacenotes", "codriverinterface"},
    {"damage", "damageinterface"},     {"arrows", "proximityinterface"},
};
constexpr const char* kLayouts[] = {"race", "interior", "race end seq"};
unsigned hidden = 0; // bit per kParts entry
int removed = 0;

bool Change(std::string& text) {
    removed = 0;
    for(const char* layout : kLayouts) {
        const std::string head = std::string("name=\"") + layout + "\">";
        size_t at = text.find(head);
        if(at == std::string::npos) {
            Log("HUD parts: Osd\\config.xml has no \"%s\" layout: the HUD is shown whole", layout);
            return false;
        }
        const size_t end = text.find("</parameter>", at);
        if(end == std::string::npos) return false;
        std::string block = text.substr(at, end - at);
        for(size_t i = 0; i < std::size(kParts); ++i) {
            if(!(hidden & (1u << i))) continue;
            const std::string line = std::string("<interface name=\"") + kParts[i].interfaceName + "\" />";
            const size_t found = block.find(line);
            if(found == std::string::npos) continue;
            block.erase(found, line.size());
            ++removed;
        }
        text.replace(at, end - at, block);
    }
    return true;
}

} // namespace

void Install() noexcept {
    const char* list = GetConfig().hudHide;
    if(!GetConfig().vr || !list[0]) return;
    std::string names;
    for(size_t i = 0; i < std::size(kParts); ++i) {
        const char* p = strstr(list, kParts[i].name);
        const size_t n = strlen(kParts[i].name);
        if(p && (p == list || p[-1] == ',') && (p[n] == 0 || p[n] == ',')) {
            hidden |= 1u << i;
            names += names.empty() ? kParts[i].name : std::string(", ") + kParts[i].name;
        }
    }
    if(!hidden) return;
    const std::wstring copy = files::WriteChanged(L"Osd\\config.xml", "hud", &Change);
    if(copy.empty() || !files::Serve(L"Osd\\config.xml", copy, nullptr)) {
        Log("HUD parts: the HUD is shown whole (the changed Osd\\config.xml could not be made)");
        return;
    }
    Log("HUD parts: left out of the race HUD: %s (%d layout lines)", names.c_str(), removed);
}

} // namespace dirt1vr::osd_parts
