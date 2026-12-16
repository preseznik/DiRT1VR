#include "stereo.h"
#include "vr_screen.h"

namespace dirt1vr::stereo {

void Install() noexcept {
    const auto* globals = ForBuild(build::kGlobals);
    if(!GetConfig().vr) return;
    if(!globals || !globals->sceneRender || !globals->camera) {
        Log("stereo: the scene-render call and camera are not known for this build; VR uses the virtual screen");
        return;
    }
    // Hook globals->sceneRender here once it is known (rFactor1VR stereo.cpp: render once per eye,
    // vr::GetStereoEyes for targets and poses, vr::MarkStereoFrame when both are drawn).
}

void OnReset() noexcept {}

} // namespace dirt1vr::stereo
