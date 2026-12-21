#include "common.h"
#include "file_redirect.h"
#include <cstdio>
#include <string>

// VR without the game's blur effects (DIRT1VR_NO_POST_BLUR, on by default from the launcher):
// DiRT's post-processing effects (postprocess\effects.xml) blur what is out of focus (depth of
// field: the front end's car before a race, camera transitions) and blur with movement (motion blur;
// the VR quality presets already turn its setting off). In a headset both only make the image look
// soft, so in VR DiRT reads a copy with every depth-of-field blurAmount and motion blurLength at 0.
// The game folder is not changed; on the monitor the game's own file is used.
namespace dirt1vr::post_blur {
namespace {

int changed = 0;

// Sets <Param name="<param>">value</Param> to 0 inside every <ParameterGroup name="<group>">.
void Zero(std::string& text, const char* group, const char* param) {
    const std::string head = std::string("<ParameterGroup name=\"") + group + "\">";
    const std::string key = std::string("<Param name=\"") + param + "\">";
    for(size_t at = text.find(head); at != std::string::npos; at = text.find(head, at + head.size())) {
        const size_t end = text.find("</ParameterGroup>", at);
        const size_t p = text.find(key, at);
        if(end == std::string::npos || p == std::string::npos || p > end) continue;
        const size_t value = p + key.size();
        const size_t close = text.find("</Param>", value);
        if(close == std::string::npos || close > end) continue;
        text.replace(value, close - value, "0.000000");
        ++changed;
    }
}

bool Change(std::string& text) {
    changed = 0;
    if(text.find("<PostProcessEffects>") == std::string::npos) return false;
    Zero(text, "Dof", "blurAmount");
    Zero(text, "MotionBlur", "blurLength");
    return changed > 0;
}

} // namespace

void Install() noexcept {
    if(!GetConfig().vr || !GetConfig().noPostBlur) return;
    const std::wstring copy = files::WriteChanged(L"postprocess\\effects.xml", "post", &Change);
    if(copy.empty() || !files::Serve(L"postprocess\\effects.xml", copy, nullptr)) {
        Log("post effects: the game's own depth of field and motion blur (no changed postprocess\\effects.xml)");
        return;
    }
    Log("post effects: depth of field and motion blur off in VR (%d effect settings)", changed);
}

} // namespace dirt1vr::post_blur
