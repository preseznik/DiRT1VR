#pragma once
#include "common.h"

// Logging-only probe of DiRT's scene render (DIRT1VR_PROBE=1, development).
//
// Confirms at runtime what static analysis of DiRT.exe 1.2 found (build::kGlobals notes): who calls
// View::Draw (0x44AEB0) and View::RenderWithCamera (0x44A290), on which thread, with which camera,
// how often per frame, whether the camera node's matrices change while the scene is drawn, and
// which render targets the main view's draw sets. It changes nothing in the game.
namespace dirt1vr::probe {

void Install() noexcept;                       // at game code ready (supported build only)
void OnPresent(IDirect3DDevice9* device) noexcept; // before each real Present
// From the SetRenderTarget hook: returns nothing, only records.
void OnSetRenderTarget(IDirect3DDevice9* device, DWORD index, IDirect3DSurface9* surface, void* caller) noexcept;
bool Active() noexcept;

} // namespace dirt1vr::probe
