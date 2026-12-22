#include "common.h"
#include "file_redirect.h"
#include <cstdio>
#include <string>

// VR without the game's blur effects (DIRT1VR_NO_POST_BLUR, on by default from the launcher):
// DiRT's post-processing effects (postprocess\effects.xml) blur what is out of focus (depth of
// field: the front end's car before a race, camera transitions) and blur with movement (motion blur;
// the VR quality presets already turn its setting off). In a headset both only make the image look
// soft, so in VR DiRT reads a copy with every depth-of-field blurAmount and motion blurLength at 0.
// DIRT1VR_NO_BLOOM (VR → VR view, off by default): the same copy also has every FinalMix bloomAmount
// at 0, so bright areas (the sky, the windscreen) no longer glow over what is next to them.
// The game folder is not changed; on the monitor the game's own file is used.
namespace dirt1vr::post_blur {
namespace {

int changed = 0, blurChanged = 0;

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
    const Config& config = GetConfig();
    if(config.noPostBlur) {
        Zero(text, "Dof", "blurAmount");
        Zero(text, "MotionBlur", "blurLength");
    }
    blurChanged = changed;
    if(config.noBloom) Zero(text, "FinalMix", "bloomAmount");
    return changed > 0;
}

} // namespace

void Install() noexcept {
    const Config& config = GetConfig();
    if(!config.vr || (!config.noPostBlur && !config.noBloom)) return;
    const std::wstring copy = files::WriteChanged(L"postprocess\\effects.xml", "post", &Change);
    if(copy.empty() || !files::Serve(L"postprocess\\effects.xml", copy, nullptr)) {
        Log("post effects: the game's own (no changed postprocess\\effects.xml)");
        return;
    }
    if(config.noPostBlur) Log("post effects: depth of field and motion blur off in VR (%d effect settings)", blurChanged);
    if(config.noBloom) Log("post effects: bloom (the glow around bright areas) off in VR (%d effects)", changed - blurChanged);
}

} // namespace dirt1vr::post_blur
