#pragma once
#include "common.h"

// Per-eye stereo for the 3D scene (not active yet).
//
// The plan follows rFactor1VR (src/stereo.cpp there): call the game's scene-render function once
// per eye, swapping the render target, depth buffer and viewport for the eye's own in device hooks,
// with the camera's view and projection patched from vr::GetStereoEyes. The EGO 1.0 addresses this
// needs (build::Globals::sceneRender, ::camera) are not known yet, so Install() only reports that,
// and the VR module shows the game on the flat virtual screen.
namespace dirt1vr::stereo {

void Install() noexcept; // at game code ready
void OnReset() noexcept; // before IDirect3DDevice9::Reset

} // namespace dirt1vr::stereo
