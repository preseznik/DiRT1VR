# DiRT 1 VR

Play Colin McRae: DiRT (2007) in a VR headset through OpenXR. Built the same way as rFactor1VR:
a `d3d9.dll` proxy runs the game's Direct3D 9 on Windows' D3D9On12, on the headset's adapter, and
a private D3D11 device owns the OpenXR session.

**Status: early (0.2.14).** Menus are shown on a flat virtual screen in the headset; in a race the
scene is drawn once per eye with head tracking in the cockpit, races start in
the cockpit (helmet view by default, or the dashboard view) with a steady cockpit camera, and the race HUD and the race menus are a panel in
the cockpit. Chase cameras and replays are shown on the flat screen. Tab opens an in-game VR settings panel. In VR the game runs at the headset's eye size whatever its resolution setting, and the
launcher puts the user's setting back after the session (see [Roadmap](#roadmap)).

## Requirements

- Windows 10/11 (64-bit) and a graphics card with Direct3D 12.
- **DiRT 1.2.0.0** without StarForce (patch 1.22), `DiRT.exe` SHA-256
  `e10268f8233b90a9c162e097ffa81b272d49824487ec80ca6d0ba6fd3cb4e3c3`. Other builds are refused for
  VR; **Launch** still starts them without VR.
- A headset with a **32-bit OpenXR runtime that supports Direct3D 11**: Virtual Desktop (VDXR),
  SteamVR (Reverb G2 and other Windows Mixed Reality headsets, Index, Vive, Pimax), Meta Quest Link,
  or another runtime's 32-bit manifest.

## Install

Run `DiRT1VR-<version>-Setup.exe` (installs for your Windows account, no administrator needed, and
adds DiRT 1 VR to the Start menu), or unpack the portable `DiRT1VR-<version>.zip` anywhere. Neither
touches the game folder: the launcher brings the renderer in only while a VR session runs.
Uninstalling first puts back anything an unfinished session left in the game folder, then asks
whether to also move the session logs and downloaded installers to the Recycle Bin (settings, seats,
driving controls and game profiles stay).

## Use

1. Run `DiRT1VR.exe` (Start menu: DiRT 1 VR). It finds the DiRT folder, or choose it with **Browse…**.
2. Choose the **VR runtime**: OpenXR (system Default) uses the PC's 32-bit OpenXR runtime; VDXR,
   SteamVR, Meta Quest Link or Other (a runtime's `.json`) picks one for DiRT only, without changing
   the PC's default. With SteamVR the launcher starts SteamVR first if it is not running. If VR does
   not start, the launcher says why when the game closes.
3. Connect the headset and click **Launch VR**. The launcher puts `d3d9.dll` into the game folder,
   starts `DiRT.exe`, and takes the file out again when the game closes.
   For a desktop shortcut without the launcher window: `DiRT1VR.exe --no-ui` (the saved settings,
   in VR; add `--flat` for the monitor).
4. The keys below are the defaults; the launcher's Controls section changes them and adds a
   controller or wheel button for recentring. Ctrl+Delete recentres: the menu screen in front of you, or the seat in a race. Ctrl+F shows or hides the frame rate display. F9 switches the race between 3D and the flat screen.
5. Tab, or Back on an Xbox controller, opens the VR settings panel (in a race or in the menus): seat,
   race HUD and menu screen. Up/Down choose a setting, Left/Right change it live, Backspace resets
   it, Enter or Tab saves, Esc cancels; on the controller the D-pad or left stick, X or Y, A and B. The HUD and screen go to `%LOCALAPPDATA%\DiRT1VR\panel.txt` (the launcher picks
   them up), the seat to `seats.txt`, for the car you drive (a car without its own seat uses the
   seat for all cars; the launcher lists and resets them). In a race, Ctrl + numpad also moves the seat: 8/2
   forward/back, 4/6 left/right, 9/3 up/down, 5 back to the game's camera.
6. After a crash or a power cut, click **Restore original files**. Launching again also restores first.

The launcher refuses to start when another `d3d9.dll` is already in the game folder, so it never
overwrites another mod's file.

Logs: `%LOCALAPPDATA%\DiRT1VR\logs\<time>-vr\` (`launcher.log` and the renderer's `proxy.log`).
The launcher keeps the newest 5 sessions' logs and removes others after 30 days. **Clean up…**
(Setup → Logs) lists what DiRT 1 VR left behind and no longer needs (older session logs, downloaded
installers, leftovers of a session) and moves what you tick to the Recycle Bin. **Help / About**
in the launcher has these instructions, the version and What's new.

## Controls

Defaults; the launcher's **Controls** section changes the keys (click, then press the new key,
with Ctrl, Alt or Shift if you want) and adds a controller or wheel button for recentring.

| Key | What it does |
| --- | --- |
| Ctrl+Delete | Recentre: the seat in a race, the menu screen in front of you elsewhere |
| Tab | VR settings panel: seat, race HUD (and whether it follows your view), menu screen, frame rate display fixed or not (Up/Down choose, Left/Right change, Backspace default, Enter or Tab save, Esc cancel) |
| Back (Xbox controller) | VR settings panel (D-pad or left stick choose and change, X or Y default, A save, B cancel) |
| F9 | The race in 3D or on the flat screen (also a controller or wheel button, and the launcher's 3D / flat button) |
| Stop VR (launcher) | Lets the headset go while DiRT goes on on the monitor |
| Ctrl+F | Frame rate display in the headset |
| Ctrl+F12 | 3D screenshot in the cockpit: both eyes side by side, `Pictures\DiRT 1 VR\DiRT1VR-<time>-SBS.jpg` (or `.png`) |
| P (in a paused race) | Photo Mode; also the controller's right-stick click. See below |
| N (in Photo Mode) | DLSS 5 on the photo, on the monitor with a runtime set up. See DLSS 5 below |
| F8 (in a race) | DLSS 5 while driving: its panel (on the monitor, with a runtime and **While driving** on) |
| Ctrl + numpad 8/2, 4/6, 9/3 | Seat forward/back, left/right, up/down (in a race); Ctrl + numpad 5 puts it back |

The game's own controls (steering, pedals, camera, menus) are unchanged; the keys the VR panel
uses are kept from the game only while the panel is open.

### Photo Mode

Pause a race (Esc or Start), then choose **Photo Mode** in the pause menu (the row under Return to
Game), press **P** or click the controller's **right stick**. The race stays frozen, the pause menu
and HUD go away, and a free camera starts where the game's camera was; from a view in the car
(cockpit, dashboard, bonnet, bumper) it starts behind the car instead, with the game's chase view
shown so the car's body is drawn (the race goes on in your view). Esc, B or Start bring the
pause menu back. The shadows hold still while you move the camera: they are refitted to it only
after a bigger turn or move. P works while DiRT's window is in front (click it if another window took the
keyboard); the controller works either way.
It works in VR (in 3D: you look around with the headset, and the camera moves where you look) and
on the monitor. The panel lists every control; **H** or **View** hides it.

| Keyboard and mouse | Controller | What it does |
| --- | --- | --- |
| W A S D, E / Q | Left stick, triggers (up / down) | Move the camera |
| Mouse | Right stick | Look around (on the monitor; in VR it turns the view) |
| Shift / Ctrl | Bumpers | Faster / slower while held (Speed row sets the base) |
| Arrows | D-pad | Panel rows: field of view and tilt (monitor), move speed |
| Page Up / Down, Z / C | D-pad with the panel hidden | Zoom and tilt (monitor) |
| Middle button | Right-stick click | Clear zoom and tilt |
| R | Y | Back to the starting view |
| P | A | Save a photo |
| H | View | Hide or show the panel |
| Esc | B or Start | Back to the pause menu |

Photos go to `Pictures\DiRT 1 VR`: on the monitor the picture without the panel, in VR both eyes
side by side (`-SBS`, or `-CROSS` with the right eye on the left for cross-eyed viewing), as JPEG
at 100 % quality or PNG (**Drive → Photos**). Coming back into Photo Mode in the same pause resumes
the last camera.

### DLSS 5 (monitor, experimental)

NVIDIA's DLSS 5 neural rendering, as in DiRT2VR: it redraws the picture with a neural network for a
photographic look. It runs **on the monitor only** (Launch, not Launch VR) and needs an NVIDIA RTX
card and **your own copy of NVIDIA's DLSS 5 Neural Rendering runtime** (`nvngx_dlssnr.dll`): DiRT 1
VR does not include, download or install it. Under **Drive → DLSS 5 (monitor)** choose the folder
that holds it; without one, or if the card or runtime refuses, everything stays as it was.

- **Photo Mode**: **N** turns DLSS 5 on or off for the picture; the panel gets a second column with
  its settings, and saved photos are the DLSS 5 picture.
- **While driving** (launcher option): every frame of the race goes through DLSS 5, under the HUD.
  **F8** opens its panel in the race (arrows or D-pad change, Esc or F8 closes). It is heavy: expect
  a much lower frame rate.
- Settings: style (Natural, Standard, Cinematic), passes (1-3), strength, tone and detail (0-200 %),
  mix with the game's picture (0-100 %), resolution (50-100 %) and foveation (off or 30-80 %).

The launcher starts DiRT on D3D9On12 for this and the 64-bit helper next to the renderer
(`dirt1vr-neural-helper.exe` with `nvngx.dll_dirt1vr.dll`) loads the runtime. Runtimes differ: the
one DiRT2VR's DLSS 5 was verified with works; another copy we tried was refused ("feature could not
be created"), in which case the game simply keeps its own picture.

## Settings

The launcher saves them in `%LOCALAPPDATA%\DiRT1VR\settings.json`; every one has a tooltip and
**Restore defaults** puts the VR settings back. **Simple view** (next to Launch) shows only the
game folder, VR runtime, VR resolution and HUD distance.

The settings are on five pages (tabs; Ctrl+1..5): **Drive** (Game, Game profiles, Direct start, Photos, DLSS 5), **VR** (VR runtime,
VR view), **HUD & screens** (Race HUD, Menu screen, Seat positions), **Controls** (Controls,
Telemetry) and **Setup** (Profiles, Logs, Updates, Launcher). Launch VR and Launch are always at the bottom.
**Setup → Launcher → Look** chooses the window from the next start: Modern (WPF, the default) or
Classic (the earlier WinForms window, same settings); `DiRT1VR.exe --classic` or `--modern` chooses
for one start.

| Section | Settings |
| --- | --- |
| Game | Game folder (every install found is in its list), Large Address Aware in VR |
| Photos | Photo Mode on or off, save as JPEG (or PNG), VR photos cross-eyed, Open photos folder |
| Monitor video | For Launch on the monitor: resolution, refresh rate, fullscreen or window, vsync, antialiasing and graphics quality (DiRT's Low, Medium, High, Ultra), each "the game's setting" unless chosen; written into DiRT's own graphics settings just before Launch, as if chosen in its options |
| DLSS 5 (monitor) | Runtime folder (your own `nvngx_dlssnr.dll`; empty: off), while driving, style, strength, tone, detail, passes, mix, resolution, foveation |
| VR runtime | Runtime for DiRT (Default, VDXR, SteamVR, Meta Quest Link, Other), OpenXR add-ons to turn off for DiRT |
| VR view | Eye resolution, 3D only in the cockpit, start in the cockpit, hide driver, hide co-driver, cockpit near clip (2-9 cm, or the game's 9.5), steady cockpit camera, trackside detail all around, keep the horizon level, frame rate display (fixed in place or following your view), what the game window shows in 3D |
| Race HUD | Distance, width, height, follows your view (or fixed in the cockpit), which parts it shows (gauges, map, time/lap/position, progress bar, pace note arrows, damage, proximity arrows, race ID panel) |
| Menu screen | Distance, width, height, curve, turns after you |
| Seat positions | The seat per car (reset one or all) |
| Controls | Driving controls (Set up…: bind wheel, pedals, shifter, Xbox controller or keys to steering, pedals, handbrake, gears, camera and pause, one by one or with the wizard, wheel rotation (DiRT's steering lock on your wheel, e.g. 540° of 900°), saved sets, every connected device listed (also one switched on later), a Live input view of the chosen device and the rows of the controls in use lit up; written into DiRT's `ActionMap` for the session over the game's own map for that device, and put back afterwards), gearbox for every race (automatic, manual or your profile's; DiRT 1 has no clutch or H-pattern), force feedback wheel weight and vibration (0-200 % of the game's own), controller rumble strength (100-400 % of the game's own), engine and braking rumble (0-100 %, on top of the game's own on the controller you drive with), recentre, settings panel (key and controller button), 3D / flat, frame rate and 3D screenshot keys, recentre button, 3D / flat button |
| VR quality | A graphics preset for VR sessions (VR Ultra, VR High, VR Balanced, VR Medium, VR Low, Potato / Low-End; or the game's own), from DiRT's own presets with motion blur off, written into DiRT's settings for the session and put back afterwards. **Recommend for this PC** sets the preset and VR resolution from the last VR session's measured frame rate (Undo puts them back); the last VR session's FPS (median and low against the headset's rate), GPU load and what limited it are shown below |
| Background play | Keep running behind other windows (on by default): DiRT keeps racing while a VR dashboard, a chat app or the launcher is in front. No pause, wheels keep their input and force feedback, the sound plays on; the keyboard only drives DiRT while it is in front. Off: DiRT pauses behind other windows (in VR it keeps drawing) |
| Telemetry | DiRT's own UDP telemetry for motion rigs and dashboards (SimHub): on/off, address, port, detail (extradata; 3 is the full 148-byte packet). Written into the game's `hardware_settings_config.xml` (`<motion>`) at launch, kept there |
| Game profiles | Several DiRT careers side by side, read straight from the save files (player, completion, unlocks). **New profile…** makes a copy of DiRT's save, the same save with every car, track and championship unlocked, or a new career; **Use this profile** puts one into DiRT (DiRT closed), the save DiRT had goes back into its own profile, and a backup comes first, so **Undo** puts it back. Delete goes to the Recycle Bin. Kept in `%LOCALAPPDATA%\DiRT1VR\game-profiles` |
| Direct start | Mode: Race (a Rally World single race against the field), Practice (its shakedown, alone) or Time trial (Rally World's Time Trial, alone against the clock: rally stages, hill climbs and circuits). Straight from DiRT's start into it: discipline, country, track, car class, car, laps, picked from the events your save has unlocked, plus the difficulty (Rookie to Pro, or DiRT's own) (the gearbox is under Controls). The launcher reads them from the save and the game's database (no game start); reading them in DiRT itself is only a fallback when the save cannot be read. The mod sets the race up inside DiRT, as Rally World's own screen does, and DiRT skips its title screen, menus, service area and shakedown, straight to the race against the field (no keys pressed); Exit in the race's pause menu and Quit on its results screen quit DiRT. DiRT's menu files are not changed. Needs a save: a new career first makes its profile on DiRT's title screen |
| Profiles | Named sets of the VR settings (Save, Load, Delete; Import/Export as .json), e.g. one per headset; not the game folder, runtime or OpenXR add-ons |
| Logs | Diagnostic logging, Open logs, Clean up… |
| Updates | Check at startup, experimental releases, Check now, Download and install |

## If something goes wrong

- **DiRT runs on the monitor only.** The launcher says why when the game closes. Usually the
  headset's software is not running, or the wrong runtime is chosen: a headset that runs through
  SteamVR (Windows Mixed Reality, Index, Vive, Pimax) or Virtual Desktop needs that runtime in
  **VR runtime**. The runtime must have a 32-bit (x86) OpenXR manifest.
- **VR starts but crashes or the picture is wrong.** Turn off the OpenXR add-ons listed under
  **VR runtime** for DiRT (⚠ marks ones known to cause trouble), then launch again.
- **DiRT crashed.** The launcher names the crash report it left in the session's log folder
  (`%LOCALAPPDATA%\DiRT1VR\logs\<time>-vr\DiRT-<process>.dmp`, with `proxy.log` beside it):
  attach both when you report the problem. The newest 3 reports are kept.
- **"Another d3d9.dll is in the game folder".** Another mod (ReShade, an FPS limiter, a wrapper)
  uses the same file. Move it out while you play in VR; the launcher never overwrites it.
- **"This DiRT.exe is not a build DiRT 1 VR knows" / "older than" / "with StarForce".** VR needs DiRT 1.2.0.0
  as patch 1.22 leaves it (the SHA-256 above), unmodified. A 1.0 or 1.1 `DiRT.exe` (the original disc release)
  is brought there by Codemasters' patches 1.2, 1.21 and then 1.22. Patches 1.2 and 1.21 also say 1.2.0.0, but are
  still wrapped in StarForce: install 1.21 and 1.22 on top. No-CD or otherwise modified executables are not supported. Launch still starts other builds without VR.
- **The game crashed or the PC lost power during a session.** Open the launcher and click
  **Restore original files** (launching again also does it). It puts back `DiRT.exe`, takes out
  `d3d9.dll` and restores the game's resolution setting.
- **The view is off to one side or too high.** Look straight ahead and press Ctrl+Delete; move the
  seat with Tab or Ctrl + numpad. Seats are saved per car.
- **Low frame rate.** Lower the eye resolution in **VR view**, keep the game's shadows and effects
  modest, and look at Ctrl+F's numbers: the eye passes are the game's own drawing (CPU), and the
  GPU line shows how busy the graphics card is and its time for a frame. A GPU near 100 % busy
  means the eye resolution or the game's effects are too much for it; a GPU well below that with a
  low frame rate means the CPU (the game, or other programs) is the limit.
- **Reporting a problem.** Turn on **Diagnostic logging**, reproduce it, then **Open logs** and
  attach `launcher.log` and `proxy.log`.

## Licences

DiRT 1 VR ships MinHook (BSD 2-Clause), the OpenXR loader (Apache 2.0, with JsonCpp) and the
.NET runtime (MIT) and the DLSS 5 caller shim from ComfyUI-DLSS5-NR (MIT): see
`licenses\THIRD-PARTY-NOTICES.txt` next to the launcher. NVIDIA and DLSS are trademarks of NVIDIA
Corporation; DiRT 1 VR contains no NVIDIA SDK or runtime. DiRT and
Codemasters are trademarks of their owners; this mod is not affiliated with them and contains no
part of the game.

## Build

Needs Visual Studio 2022 or later with the C++ x86 tools, the Windows SDK, Python 3 and the .NET 10 SDK.

```powershell
tools\build.ps1            # MinHook + OpenXR-SDK (pinned, verified), the 32-bit d3d9.dll, then the launcher
tools\build.ps1 -NativeOnly
```

`tools\verify-package.ps1` checks a release (package.ps1 runs it).

The renderer lands in `build\native\bin\d3d9.dll` and is copied next to the launcher as `renderer\d3d9.dll`.

`tools\package.ps1` makes a release: a Release renderer without the test hooks, the self-contained
launcher, `artifacts\package\DiRT1VR-<version>.zip` and the Inno Setup 7 installer
`DiRT1VR-<version>-Setup.exe` (from `installer\DiRT1VR.iss`). The version is `<Version>` in
`launcher\DiRT1VR.csproj`.

## How it works

| Part | Where | From |
| --- | --- | --- |
| Forward every system `d3d9.dll` export, intercept `Direct3DCreate9` | `src/proxy.cpp`, `tools/generate_exports.py` | rFactor1VR |
| Hash gate: only the known `DiRT.exe` gets game hooks | `src/host.cpp`, `src/game_build.h` | rFactor1VR |
| Device hooks: CreateDevice, Reset, Present | `src/device_hooks.cpp` | rFactor1VR (cut down) |
| D3D9On12 + OpenXR: virtual screen, eye planes, projection layer | `src/vr_screen.cpp` | rFactor1VR (no pointer, mirror, effects) |
| In-game settings panel (Tab, controller Back), its picture and its keys and buttons kept from the game (DirectInput keyboard, XInputGetState of xinput1_3) | `src/settings_panel.cpp`, `src/input_filter.cpp` | rFactor1VR seat panel, DIRT3VR pad filter |
| Trackside detail all around: the scene's culling frusta (0x7D8810, 0x7DEFF0, 0x7DFF90, before the eye passes) built from a cull camera turned with the head and widened to both eyes + 12° | `src/stereo.cpp` (HookCull) | new |
| Per-eye stereo: View::Draw once per eye, eye pose and field of view on the main camera | `src/stereo.cpp` | new (Neon engine) |
| Shadows fitted once to the game camera (widened to both eyes), receivers per eye | `src/stereo.cpp` (Shadows::Render 0x4205C0, receivers at 0x42244B) | new (DiRT2VR/GRIDAUTOSPORTVR idea) |
| Which camera: per eye only in or on the player car (its bounding box), flat screen for chase, flybys, replays | `src/stereo.cpp` (StereoView) | new (DIRT3VR/DiRT2VR idea) |
| Races start in the cockpit: dashboard or helmet view (`DIRT1VR_START_VIEW`; the race start's lookup of the saved view) | `src/cockpit_start.cpp` (ViewManager::FindView 0x6B7E60) | DiRT2VR cockpit_start |
| Steady cockpit: the camera's pose in the car averaged over ~1 s, so the game's head/body motion does not move the eyes | `src/stereo.cpp` (SteadyCockpit; player car matrix at car +0x40) | DIRT3VR steady cockpit |
| Shadows once a frame: the second eye pass skips drawing the cascades (Shadows::DrawCascade 0x41F0A0) and keeps the first eye's maps | `src/stereo.cpp` (HookCascade) | rFactor1VR shadows once |
| 3D screenshots (Ctrl+F12) | `src/screenshot.cpp`, `src/vr_screen.cpp` (PollShotKey) | DIRT3VR screenshot |
| Photo Mode: a free camera in a paused race (the pause menu stops the race's telemetry task, 0x416380), drawn per eye in VR or flat without HUD and menus; the race's devices frozen | `src/photo_mode.cpp`, `src/race_clock.cpp`, `src/stereo.cpp` (FlatPhotoDraw), `src/input_filter.cpp` | DiRT2VR photo_mode |
| DLSS 5 on the monitor: the picture copied from D3D9On12 to a D3D12 then D3D11 shared texture (fences), redrawn by NVIDIA's runtime in a 64-bit helper (shared memory protocol, keyed mutex, job object), copied back; in Photo Mode on the still camera, while driving before the HUD (the OSD plug-in render, 0x70C000) | `src/neural.cpp`, `src/neural_bridge.cpp`, `src/neural_protocol.h`, `tools/neural-helper`, `launcher/Core/NeuralRendering.cs` | DiRT2VR neural rendering (desktop bridge) |
| Frame rate display (Ctrl+F, launcher option) | `src/perf_display.cpp`, `src/vr_screen.cpp` (PerfLayer) | DiRT2VR performance_display |
| Game window in VR: the back buffer through a flip-model DXGI swap chain (windowed D3D9On12 Present leaves it black); in 3D the left eye or both eyes drawn into it first | `src/window_present.cpp`, `src/stereo.cpp` (BeforePresent), `src/desktop_mirror.h` | rFactor1VR window_present, desktop_mirror |
| Seats per car: the player car's id from its data path ("neon:/data/cars/<id>") in the car's resource list | `src/stereo.cpp` (UpdateCarId), `src/vr_screen.cpp` (seats.txt), `launcher/SeatPositions.cs` | DiRT2VR SeatPositions |
| Large Address Aware for VR sessions, journalled and cleared after play | `launcher/GameInstall.cs`, `SessionJournal.cs` | DiRT2VR LargeAddressAware |
| Car detail by distance only in VR (no forward-view culling of opponents' LOD) | `src/stereo.cpp` (CarManager::SelectLods 0x840AC0) | new (DiRT2VR/GRID2VR idea) |
| VR: the game runs at the headset's eye size (settings reader, display modes) | `src/eye_resolution.cpp`, `src/device_hooks.cpp` | new |
| Keep rendering while the window is dragged or resized | `src/window_pause.cpp` | new |
| Scene probe (DIRT1VR_PROBE=1, logging only) | `src/scene_probe.cpp` | new |
| Launcher: folder, hash check, session journal, restore | `launcher/` (C#, WinForms) | rFactor1VR's session journal, DiRT2VR's flow |

All renderer settings come from `DIRT1VR_*` environment variables set by the launcher; without
`DIRT1VR_ACTIVE=1` the proxy passes straight through to Windows.

## Roadmap

1. Proxy loads, the hash gate logs "supported", the game runs on the desktop.
2. Virtual screen in the headset (menus and driving).
3. Per-eye stereo with head tracking in a race (done: View::Draw 0x44AEB0 drawn per eye, camera
   node layout confirmed at runtime; see `src/stereo.cpp`).
4. Eye images at the headset's resolution (done: offered as a display mode) and the race HUD on
   its own panel (done: `DIRT1VR_HUD_CM=distance,width,drop`).
5. Game resolution follows the headset in VR (done: `src/eye_resolution.cpp`, the launcher restores
   the setting). Seat adjustment (done: Ctrl + numpad). Menus and HUD keep the game's 16:9 shape at the eye size
   (done). Installer and portable zip (done).
6. 0.1.3 (done): 3D only in the cockpit, cockpit start, steady cockpit camera, Large Address
   Aware, seats per car, shadows once a frame, frame rate display.
7. 0.1.4 (done): F9 VR key, level horizon, game window mirror, launcher sections, log
   cleanup, updates and Help / About, rebindable controls, menu screen height/curve/follow, OpenXR
   add-on handling, game folder detection, troubleshooting and licences, package verification and
   end-to-end tests, field of view crop and VR antialiasing.
8. 0.1.5 (done): dashboard view start by default, crash reports, intro skip, settings profiles
   and simple view, 3D screenshots, release publish script.
9. 0.1.6 (done): telemetry settings, pad rumble strength, repeatable end-to-end races
   (`--launch --set`).
10. 0.1.7 (done): direct stage start, driving controls, new launcher look and pages, the helmet
   view's steering wheel in both eyes (per-eye shadow mask), helmet view default again.
11. 0.1.8 (done): WPF launcher (Modern) as the default, the WinForms one kept as Classic
   (Setup → Launcher → Look, `--classic` / `--modern`); shared launcher core; smaller single file.
12. 0.1.9 (done): DiRT 1's save read directly (AES container, unlock table) and its game database
   (`database\cmr6game.bin`), so Direct start lists the save's own events without starting the game;
   game profiles (copy, everything unlocked, new career; use, undo, delete).

Fixed (helmet view, steering wheel rim black in the left eye): the sun's shadows are drawn as a
screen-space mask that rebuilds each pixel's position with a centred field of view (`screenProj`);
an eye's is off-centre, so the mask was shifted sideways and put the rim in shadow. In the eye
passes the two shaders that use it get the eye's field of view (`src/shadow_mask.cpp`;
`DIRT1VR_SHADOW_MASK_FIX=0` turns it off for comparison). Found with an apitrace capture: in the test
build, `DIRT1VR_APITRACE=<apitrace's 32-bit wrappers\d3d9.dll>` with `TRACE_FILE=<file>` puts apitrace
between the game and the mod's D3D9On12 device.
