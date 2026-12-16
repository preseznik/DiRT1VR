# DiRT 1 VR

Play Colin McRae: DiRT (2007) in a VR headset through OpenXR. Built the same way as rFactor1VR:
a `d3d9.dll` proxy runs the game's Direct3D 9 on Windows' D3D9On12, on the headset's adapter, and
a private D3D11 device owns the OpenXR session.

**Status: scaffold (0.1.0).** The game is shown on a flat virtual screen in the headset. Per-eye
stereo with head tracking comes next, once DiRT's scene-render call and camera are found in
`DiRT.exe` (see [Roadmap](#roadmap)).

## Requirements

- Windows 10/11 (64-bit) and a graphics card with Direct3D 12.
- **DiRT 1.2.0.0** (patch 1.21), `DiRT.exe` SHA-256
  `e10268f8233b90a9c162e097ffa81b272d49824487ec80ca6d0ba6fd3cb4e3c3`. Other builds are refused for
  VR; **Launch** still starts them without VR.
- A headset with a **32-bit OpenXR runtime that supports Direct3D 11**, such as Virtual Desktop
  (VDXR) or SteamVR.

## Use

1. Run `DiRT1VR.exe`. It finds the DiRT folder, or choose it with **Browse…**.
2. Connect the headset and click **Launch VR**. The launcher puts `d3d9.dll` into the game folder,
   starts `DiRT.exe`, and takes the file out again when the game closes.
3. Ctrl+Delete recentres the screen in front of you.
4. After a crash or a power cut, click **Restore original files**. Launching again also restores first.

The launcher refuses to start when another `d3d9.dll` is already in the game folder, so it never
overwrites another mod's file.

Logs: `%LOCALAPPDATA%\DiRT1VR\logs\<time>-vr\` (`launcher.log` and the renderer's `proxy.log`).

## Build

Needs Visual Studio 2022 or later with the C++ x86 tools, the Windows SDK, Python 3 and the .NET 10 SDK.

```powershell
tools\build.ps1            # MinHook + OpenXR-SDK (pinned, verified), the 32-bit d3d9.dll, then the launcher
tools\build.ps1 -NativeOnly
```

The renderer lands in `build\native\bin\d3d9.dll` and is copied next to the launcher as `renderer\d3d9.dll`.

## How it works

| Part | Where | From |
| --- | --- | --- |
| Forward every system `d3d9.dll` export, intercept `Direct3DCreate9` | `src/proxy.cpp`, `tools/generate_exports.py` | rFactor1VR |
| Hash gate: only the known `DiRT.exe` gets game hooks | `src/host.cpp`, `src/game_build.h` | rFactor1VR |
| Device hooks: CreateDevice, Reset, Present | `src/device_hooks.cpp` | rFactor1VR (cut down) |
| D3D9On12 + OpenXR: virtual screen, eye planes, projection layer | `src/vr_screen.cpp` | rFactor1VR (no HUD, panel, pointer, mirror, effects) |
| Per-eye stereo (stub) | `src/stereo.cpp` | to do |
| Launcher: folder, hash check, session journal, restore | `launcher/` (C#, WinForms) | rFactor1VR's session journal, DiRT2VR's flow |

All renderer settings come from `DIRT1VR_*` environment variables set by the launcher; without
`DIRT1VR_ACTIVE=1` the proxy passes straight through to Windows.

## Roadmap

1. Proxy loads, the hash gate logs "supported", the game runs on the desktop.
2. Virtual screen in the headset (menus and driving).
3. Confirm at runtime the scene-render call and camera found by static analysis of `DiRT.exe`
   (Neon engine; candidates View::RenderWithCamera 0x44A290 and the camera node layout noted in
   `src/game_build.h`), fill `build::Globals`, and render the scene once per eye with head tracking.
4. HUD on its own layer, seat adjustment, installer and packaging.
