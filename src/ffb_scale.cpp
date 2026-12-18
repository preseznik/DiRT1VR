#include "common.h"
#include "file_redirect.h"
#include <cstdio>
#include <cstdlib>
#include <string>

// Wheel weight and vibration (DIRT1VR_FFB_WEIGHT / DIRT1VR_FFB_EFFECTS=PERCENT, 0-200; unset or
// 100: the game's own). DiRT 1 sets its force feedback per wheel in forcefeedback\devicesetup.xml:
// <FFBDevice name scaleForce scaleFriction baseFriction maxFriction scaleEffects delay />, an entry
// per known wheel and "default" for the others. DiRT reads a copy with every wheel's linear forces
// and friction (scaleForce, scaleFriction, maxFriction) times the weight and its effects (bumps,
// surfaces, impacts: scaleEffects) times the vibration. The Xbox controller's entry is left alone:
// its rumble has its own settings (pad_rumble.cpp).
namespace dirt1vr::ffb_scale {
namespace {

double weight = 1, effects = 1;
int changed = 0;

bool Scale(std::string& element, const char* attribute, double by) {
    const std::string head = std::string(attribute) + "=\"";
    const size_t at = element.find(head);
    if(at == std::string::npos) return false;
    const size_t begin = at + head.size(), end = element.find('"', begin);
    if(end == std::string::npos) return false;
    char* stop = nullptr;
    const std::string old = element.substr(begin, end - begin);
    const double value = strtod(old.c_str(), &stop);
    if(stop == old.c_str()) return false;
    char text[32];
    snprintf(text, sizeof text, "%.3f", value * by);
    element.replace(begin, end - begin, text);
    return true;
}

bool Change(std::string& text) {
    changed = 0;
    size_t at = 0;
    while((at = text.find("<FFBDevice ", at)) != std::string::npos) {
        const size_t end = text.find("/>", at);
        if(end == std::string::npos) return false;
        std::string element = text.substr(at, end - at);
        if(element.find("XBOX") == std::string::npos && element.find("Xbox") == std::string::npos) {
            bool any = false;
            any |= Scale(element, "scaleForce", weight);
            any |= Scale(element, "scaleFriction", weight);
            any |= Scale(element, "maxFriction", weight);
            any |= Scale(element, "scaleEffects", effects);
            changed += any;
            text.replace(at, end - at, element);
        }
        at += element.size();
    }
    return changed > 0;
}

unsigned Percent(const wchar_t* name) {
    wchar_t value[8]{};
    return GetEnvironmentVariableW(name, value, 8) ? (std::min)(unsigned(_wtoi(value)), 200u) : 100;
}

} // namespace

void Install() noexcept {
    const unsigned w = Percent(L"DIRT1VR_FFB_WEIGHT"), e = Percent(L"DIRT1VR_FFB_EFFECTS");
    if(w == 100 && e == 100) return;
    weight = w / 100.0;
    effects = e / 100.0;
    const std::wstring copy = files::WriteChanged(L"forcefeedback\\devicesetup.xml", "ffb", &Change);
    if(copy.empty() || !files::Serve(L"forcefeedback\\devicesetup.xml", copy, nullptr)) {
        Log("force feedback: the game's own wheel weight and vibration (forcefeedback\\devicesetup.xml could not be changed)");
        return;
    }
    Log("force feedback: wheel weight %u%%, vibration %u%% (%d wheel setups)", w, e, changed);
}

} // namespace dirt1vr::ffb_scale
