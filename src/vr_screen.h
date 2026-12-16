#pragma once
#include "common.h"

// OpenXR output for the game (from rFactor1VR src/vr_screen.h).
//
// The game renders through D3D9On12 on a D3D12 device this module creates on the OpenXR
// runtime's adapter. Every image the headset shows is a "plane": a D3D9 render-target texture
// on the game device, whose underlying D3D12 resource is copied into a shared texture, which a
// private D3D11 device (owner of the OpenXR session) blits into an OpenXR swapchain.
//
// Frame loop (all on the game thread, in the Present hook): end the frame begun at the previous
// Present (copy its planes, submit layers), then xrWaitFrame/xrBeginFrame the next one and locate
// its views, which the game's next frame renders with.
//   - Without stereo: the back buffer on a flat virtual screen (quad layer).
//   - With stereo (stereo.cpp, once the game's scene render is known): the scene is drawn once per
//     eye into this module's eye targets with the poses from GetStereoEyes, and MarkStereoFrame
//     submits them as a projection layer.
namespace dirt1vr::vr {

// Before the D3D9 object exists: OpenXR instance, system, adapter, D3D12 device and queue,
// D3D11 device and session. On success returns AddRef'd D3D12 device and queue for D3D9On12.
bool Prepare(IUnknown** d3d12Device, IUnknown** d3d12Queue) noexcept;

// Game thread, inside the Present hook, before the real Present.
void OnPresent(IDirect3DDevice9* device) noexcept;

// One eye of the frame being rendered.
struct Eye {
    IDirect3DSurface9* target{};   // eye render target (owned by this module, valid until the next Present)
    IDirect3DSurface9* depth{};    // matching depth buffer
    UINT width{}, height{};
    float tanLeft{}, tanRight{}, tanUp{}, tanDown{}; // field of view tangents (left and down negative)
    // Eye relative to the recentred head reference, as a change to the game camera's view matrix:
    // V_eye = V_game * viewAdjust (row vectors, left-handed game camera space, metres).
    float viewAdjust[16]{};
};

// Game thread, before the main scene renders: true if this frame should be drawn in stereo, with
// both eyes filled in. Recentres on the first stereo frame after a mono one.
bool GetStereoEyes(IDirect3DDevice9* device, Eye (&eyes)[2]) noexcept;

// Both eyes were drawn this frame: submit them as a projection layer at the next Present.
void MarkStereoFrame() noexcept;

// Before IDirect3DDevice9::Reset: releases the D3DPOOL_DEFAULT resources this module owns.
void OnReset() noexcept;

// At ExitProcess, while the runtime and graphics DLLs are still loaded: destroys the OpenXR
// swapchains, spaces, session and instance.
void Shutdown() noexcept;

} // namespace dirt1vr::vr
