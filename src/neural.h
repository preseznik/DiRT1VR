#pragma once
#include "neural_protocol.h"
#include <d3d9.h>
#include <cstdint>

// DLSS 5 Neural Rendering on the monitor (opt-in, the player's own nvngx_dlssnr.dll), ported from
// DiRT2VR: in Photo Mode (N) and, with DIRT1VR_NEURAL_LIVE=1, while driving (F8 panel). The game's
// D3D9 picture goes D3D9On12 -> a shared D3D12/D3D11 texture -> the x64 helper
// (tools/neural-helper) and back. Never in VR sessions; anything unsupported keeps the game's own
// picture.
namespace dirt1vr::neural {

enum class State { Off, Starting, On, Failed };

// Logs the configuration once (from proxy.cpp). DIRT1VR_NEURAL_RUNTIME (the folder with
// nvngx_dlssnr.dll) and DIRT1VR_NEURAL_HELPER (dirt1vr-neural-helper.exe), both absolute.
void Install() noexcept;
bool Configured() noexcept;    // a monitor session with the runtime and helper
bool LiveRequested() noexcept; // also while driving (DIRT1VR_NEURAL_LIVE=1)

// Photo Mode: processes the back buffer and waits for the result. While sceneKey (the camera)
// and the settings stay the same, the last result is shown again: DLSS 5 amplifies tiny
// frame-to-frame differences, so a still would flicker.
State ApplyStill(IDirect3DDevice9* device, uint64_t sceneKey) noexcept;
void ForgetStill() noexcept;
// Driving: the finished scene before the race HUD is drawn on it (the current render target),
// replaced by the previous frame's result (one frame of latency). Once per frame.
bool ApplyLive(IDirect3DDevice9* device) noexcept;
State LiveState() noexcept;

// The look, from the launcher (DIRT1VR_NEURAL_STYLE/STRENGTH/TONE/DETAIL/PASSES/MIX/RESOLUTION/
// FOVEATION), changed in the game for the session.
bridge::NeuralSettings Settings() noexcept;
void SetSettings(const bridge::NeuralSettings& settings) noexcept;
enum class Option { Style, Strength, Tone, Detail, Passes, Mix, Resolution, Foveation, Count };
// One option row's text; dim when it has no effect now.
void Describe(Option option, const wchar_t*& label, wchar_t (&value)[32], bool& dim) noexcept;
void Adjust(Option option, int direction) noexcept;

void OnReset() noexcept; // the game's device is reset: its D3D9 surfaces go
} // namespace dirt1vr::neural
