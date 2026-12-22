# Changelog

## 0.2.24

- **Meta Quest Link (Oculus)** as the VR runtime is found again with the current Meta Horizon Link app, which
  installs to Program Files\Meta Horizon (the launcher looked only in the older Oculus folder), and wherever
  else the PC registers it.
- Meta's 32-bit OpenXR runtime (Meta Horizon Link 210) has closed 32-bit games as the VR session starts,
  inside its own code (RuntimeIPCServiceClient_32.dll). The launcher now says so under VR runtime when that
  runtime is chosen or is the PC's default, and after such a crash it suggests SteamVR, which runs the
  headset over Quest Link or Air Link too.
- A likely fix for that crash: with Meta's runtime, VR now starts its session before asking for the eye size,
  the order of 32-bit VR games that are not known to crash. It is not confirmed on Meta Horizon Link 210 yet;
  if DiRT still closes as VR starts, choose SteamVR. Other runtimes are unchanged.
- **No bloom (glow around bright areas) in VR** (VR → VR view, off by default): DiRT lets the sky, the
  windscreen and lights glow over what is next to them, which in a headset can look hazy. The game on the
  monitor keeps its own effects.
- When the graphics driver reset the GPU because it stopped responding ("GPU hung"), the launcher now says so
  instead of pointing at video memory, with what to try (a lower VR resolution, antialiasing or quality, no
  overclock, an updated driver).
- The performance summary names the graphics card VR rendered on, not the main display's (on a laptop that
  was the built-in graphics).

## 0.2.23

- The menus no longer open far below eye level before the first race with Virtual Desktop: the
  menu screen waits for the headset's tracked position (the runtime's first pose is a placeholder).
- When the graphics driver stops the GPU (device removed), the log names its reason and how much of
  the graphics card's memory DiRT used, and the launcher says so after the crash, with what to try.
- The renderer's log shows DiRT's use of the graphics card's memory every 30 seconds.
- Less video memory in VR (about 100 MB less in a race at a Quest's 150% eye size): the eyes no
  longer have depth buffers they never used, antialiasing is resolved straight into them, the
  monitor's copy of the picture is at most 1280 pixels on its longer side, and the menu screen's images are let
  go during a race (and the eyes' in the menus).
- **No depth-of-field or motion blur in VR** (VR → VR view, on by default): DiRT blurs what is out of
  focus (the car before a race, the menus' background, camera changes) and with movement; in the
  headset that only looks soft. The game on the monitor keeps its own effects.
- Controller rumble: the engine is now felt on both motors (many pads hardly turn their light motor
  at these speeds), with added wheelspin, a short kick at each gear change and a stronger rev-limiter pulse.

## 0.2.22

- With the car's reflections on (DiRT's own default, until its graphics options are first saved),
  the car's interior and the track near it were missing in VR. They are drawn again.
- The menus are no longer cut off at the sides when DiRT's options were never saved (aspect
  "normal"): in VR the game lays them out for 16:9, as with the aspect its options write.
- When DiRT has no hardware settings yet, the launcher puts DiRT's own defaults in place first, so
  the VR quality preset, antialiasing and monitor settings apply from the first start.
- The renderer's log names any of the game's textures or buffers that could not be created (out of
  video memory, for one).

## 0.2.21

- **Clean up…** (Setup → Logs): lists what DiRT 1 VR left behind and no
  longer needs, with its size, and moves only what you tick to the Recycle Bin. That is downloaded
  installers of this version or older (checked against their download), unfinished downloads, session
  logs older than the newest five, crash dumps (not ticked), the record of an unfinished session whose
  game folder is gone, and, with no unfinished session, a d3d9.dll identical to this version's
  renderer or DiRT 1 VR's own controller maps the game no longer uses. NVIDIA's shader cache for DiRT
  is offered unticked. Everything is checked again just before it is moved, and nothing is moved
  while DiRT runs. DiRT's saves and settings, and your DiRT 1 VR settings, seats, driving controls
  and game profiles, are never listed. An unfinished session still needs Restore original files.
- The automatic log pruning only takes the launcher's own dated session folders, and none holding a
  link.
- Uninstalling asks whether to also move the session logs and downloaded installers to the Recycle
  Bin (No by default). Settings, seats, driving controls and game profiles stay for a reinstall.

## 0.2.20

- **VR: trackside objects no longer vanish when you turn your head away from them.** The race picks the
  scenery it draws in one pass before the two eyes are drawn, and part of it (shelters, booths, gantries
  and other trackside meshes) was picked by the game's straight-ahead view rather than your head's: a
  shelter beside the road could disappear while still in view. That pass now follows your head.

## 0.2.19

- **VR no longer crashes after the DiRT logo on a first start or with fullscreen on.** A new install (no
  hardwaresettings folder yet) starts DiRT in fullscreen at 800x600, and in VR that left the game without
  a 3D device: it crashed before the menus. In VR the game now always runs in a window.
- Launcher: the build VR needs is named for what it is, 1.2.0.0 as patch **1.22** leaves it (without
  StarForce). A 1.2.0.0 still wrapped in StarForce (patch 1.2 or 1.21) is recognised, and the launcher says
  to install 1.21 and 1.22 on top; older builds are told to install 1.2, 1.21 and 1.22.

## 0.2.18

- **Photo Mode's shadows hold still**: DiRT fitted its shadows to the camera's view every frame, so
  with the free camera turning or moving they crawled and changed with the view. In Photo Mode they
  are fitted to a held camera (a slightly wider view), refitted only after a turn of about 12° or a
  move of 1.5 m. On the monitor and in VR.
- **Photo Mode from a view in the car** (cockpit, dashboard, bonnet, bumper) starts behind the car
  with the game's chase view shown, so the car's body is drawn (a view in the car draws only its
  inside). Leaving Photo Mode puts your view back.
- Launcher: **Drive → Monitor video**: resolution, refresh rate, fullscreen or window, vsync,
  antialiasing and graphics quality (DiRT's own Low, Medium, High, Ultra) for Launch on the
  monitor. Each is the game's setting unless chosen; a choice is written into DiRT's graphics
  settings just before Launch, as if chosen in its options. VR keeps its own settings.

## 0.2.17

- **Photo Mode in the pause menu**: a Photo Mode row under Return to Game, chosen like the other
  rows (keyboard, controller or wheel), in VR and on the monitor (only with Photo Mode on, **Drive →
  Photos**). Back from Photo Mode is the pause menu again. The game's files are not changed: DiRT
  reads changed copies of its pause menu layout and screen.
- Photo Mode on the monitor: the field of view and zoom now change the picture (and the saved
  photo); DiRT set its own field of view again while it drew.
- Photo Mode: P pressed while the pause menu is still coming up now waits for it (up to 1.5 s)
  instead of being dropped. The session log says when P was pressed while another window had the
  keyboard, and the focus lines name the program in front.
- Game file copies: DiRT asks a file's size before it reads it; the copies' own sizes are reported.

## 0.2.16

**DLSS 5 on the monitor (experimental).** NVIDIA's DLSS 5 neural rendering, for
Photo Mode and, if you like, while driving. It needs an NVIDIA RTX card and your own copy of the
DLSS 5 Neural Rendering runtime (`nvngx_dlssnr.dll`); DiRT 1 VR does not include or download it.

- Launcher: **Drive → DLSS 5 (monitor)**: the runtime folder, while driving, style (Natural,
  Standard, Cinematic), passes, strength, tone, detail, mix, resolution and foveation.
- Photo Mode: **N** turns DLSS 5 on or off for the picture, with its settings in a second column of
  the panel; saved photos are the DLSS 5 picture.
- While driving: every frame redrawn under the HUD, **F8** opens its panel in the race. Heavy: the
  frame rate drops a lot.
- On the monitor only (Launch). Without a runtime, or when the card or runtime refuses, the game
  keeps its own picture.
- DiRT on D3D9On12 on the monitor no longer hangs when it quits.
- Launcher: a DiRT.exe older than 1.2.0.0 (the 1.0 / 1.1 disc release) now says its version and
  that Codemasters' patches 1.2 and 1.21 bring it to the build VR needs; the session log notes the
  FileVersion of any unknown build.

## 0.2.15

**Photo Mode.** Pause a race and press P (or click the controller's right stick): the race stays
frozen, the pause menu and HUD go away, and a free camera starts where the game's camera was, in VR
(3D, look around with the headset) and on the monitor.

- Move with W A S D and E / Q or the left stick and triggers, look with the mouse or right stick,
  Shift / Ctrl or the bumpers for faster or slower; on the monitor also field of view, zoom and tilt.
- P or A saves a photo in `Pictures\DiRT 1 VR`: in VR both eyes side by side (or cross-eyed), on the
  monitor the picture without the panel. Esc, B or Start goes back to the pause menu; coming back in
  the same pause resumes the last camera.
- Launcher: a **Photos** section under Drive (Photo Mode on or off, JPEG or PNG, cross-eyed, Open
  photos folder).
- 3D screenshots (Ctrl+F12) are now JPEG at 100 % quality by default (the Photos section switches
  back to PNG), and no longer fail at high eye resolutions for lack of memory.

## 0.2.14

The first public release of DiRT 1 VR: stereo VR with head tracking for Colin McRae: DiRT (2007),
with a desktop launcher.

**Install**

- You need Windows 10/11 (64-bit) with a Direct3D 12 graphics card, **DiRT 1.2.0.0** (patch 1.21),
  and a headset with a **32-bit OpenXR runtime**: Virtual Desktop (VDXR), SteamVR (Reverb G2 and
  other Windows Mixed Reality headsets, Index, Vive, Pimax) or Meta Quest Link.
- Run `DiRT1VR-0.2.14-Setup.exe` (for your Windows account, no administrator needed), or unpack the
  portable `DiRT1VR-0.2.14.zip` anywhere. Neither touches the game folder: the launcher brings the
  renderer in only while a VR session runs, and puts every changed game file back when DiRT closes.
- The installer isn't signed, so Windows SmartScreen may ask before it runs it. The launcher updates
  itself from these releases.

**What's in it**

- **3D in the cockpit:** each eye drawn on its own with head tracking, at your headset's resolution,
  in the helmet view (default) or the dashboard view, with a steady cockpit camera. Menus, loading
  screens, chase cameras and replays are on a curved virtual screen in front of you; F9 switches the
  race between 3D and that screen. Ctrl+Delete (or a controller or wheel button) recentres.
- **Race HUD in the car:** its own panel, fixed in the cockpit or following your view, with a choice
  of which parts it shows (gauges, map, times, pace note arrows, damage and more).
- **VR settings panel in the game:** Tab, or Back on an Xbox controller, changes the seat, HUD and
  menu screen live. Seats are saved per car; Ctrl + numpad moves the seat too.
- **Direct start:** Race (a Rally World single race against the field), Practice (its shakedown) or
  Time trial (rally stages, hill climbs and circuits), picked in the launcher from what your save has
  unlocked, with difficulty and gearbox. The mod sets the race up inside DiRT and skips the title
  screen and menus; your save is read directly, without starting the game.
- **Game profiles:** several DiRT careers side by side, a new career, or your save with everything
  unlocked, with a backup and Undo before each switch.
- **Driving controls:** bind wheel, pedals, shifter, Xbox controller or keys with a wizard and a
  live input view, wheel rotation, force feedback weight and vibration, controller rumble with engine
  and braking effects.
- **Picture and speed:** VR quality presets (VR Ultra to Potato) with motion blur off, *Recommend for
  this PC* from your last session's frame rate, an FPS, CPU and GPU display (Ctrl+F), hide driver and
  co-driver, cockpit near clip, trackside detail all around, corrected shadows and opponent car
  detail in both eyes, and 3D screenshots (Ctrl+F12).
- **More:** background play (DiRT keeps racing behind a VR dashboard), DiRT's UDP telemetry for
  SimHub and motion rigs, VR settings profiles per headset, Stop VR to hand back the headset while
  DiRT goes on on the monitor, `--no-ui` for a desktop shortcut, and a Modern or Classic launcher
  look.

New since 0.2.13: the Direct start **Mode** (Race, Practice, Time trial). The time trial keeps its
own choice of stage and car; Exit in the pause menu and Quit after the run quit DiRT, as for a race.
The full history is in [CHANGELOG.md](https://github.com/preseznik/DiRT1VR/blob/main/CHANGELOG.md).

**Known limits**

- Only DiRT 1.2.0.0 with patch 1.21 (`DiRT.exe` SHA-256 `e10268f8…`) runs in VR; **Launch** still
  starts other builds on the monitor.
- Chase cameras and replays are shown on the flat virtual screen, not in 3D.
- Another mod's `d3d9.dll` (ReShade, an FPS limiter) can't run alongside it; the launcher never
  overwrites one.
- Wheels and force feedback have had little testing so far. Please report how they behave.

To report a problem, turn on **Setup → Logs → Diagnostic logging**, play until it happens, then
click **Open logs** and attach `launcher.log` and `proxy.log` from the newest session folder.

## 0.2.13

- The frame rate display shows the game's CPU load: all cores, and its busiest thread (near 100 %
  there means the game's own thread holds the frame rate back). The display stays fixed in place by
  default (its toggle is in the VR settings panel and the launcher, since 0.2.8).
- Before each launch, an NVIDIA shader cache file of DiRT that has grown to 512 MB or more is removed
  (the driver builds it again): too large, it can close the 32-bit game while it loads.
- `DiRT1VR.exe --no-ui` (or `--launch`) starts DiRT in VR with the saved settings without the launcher
  window, for a desktop shortcut; `--flat` for the monitor.

## 0.2.12

- **Hide driver** and **Hide co-driver** (VR section, off by default): your own driver's or
  co-driver's body is left out of the cockpit in VR, for a headset view without a second pair of
  arms. The flat screen still shows them.
- **Cockpit near clip** (VR section, 5 cm by default; 10 = the game's own 9.5 cm): how close to your
  eyes the cockpit is still drawn, so leaning toward a pillar or the dashboard no longer cuts it open.
- **Stop VR** and **3D / flat** buttons in the launcher while a VR session runs: Stop VR lets the
  headset go and DiRT goes on on the monitor; 3D / flat switches the race like the F9 key.
- **3D / flat button** (Controls): a game controller's or wheel's button that switches the race
  between 3D and the flat screen, as the key.
- Before a launch the launcher asks when a controller or wheel your driving controls use isn't
  connected.
- When the mod's renderer did not load into DiRT (or an antivirus removed it while the game ran), the
  launcher says so after the session.

## 0.2.11

- **VR quality** presets (VR section): VR Ultra, VR High, VR Balanced, VR Medium, VR Low and
  Potato / Low-End, or the game's own settings (the default). They come from DiRT's own presets
  with motion blur off, and are written into DiRT's graphics settings for VR sessions only (put back
  after play, as the antialiasing).
- **Recommend for this PC**: sets the VR quality and resolution from the last VR session's measured
  frame rate (GPU-limited: a lower resolution; CPU-limited: a lighter preset; holding the headset
  rate with the GPU under 70 %: a sharper resolution). **Undo** puts them back.
- The launcher shows the last VR session: FPS median and low against the headset's rate, GPU load,
  what limited it, the eye size and the graphics card. The mod writes performance-summary.json into
  each VR session's log folder.
- Background play: logs DiRT's sound buffers (DiRT 1 plays through OpenAL).

## 0.2.10

- **Keep running behind other windows** (on by default, next to Skip the intro movie): DiRT keeps
  racing while another window is in front: it no longer pauses on the monitor, wheels and other
  DirectInput controllers keep their input and force feedback, and the sound plays on. The keyboard
  and mouse still only reach DiRT while it is in front. Off: DiRT's own behaviour (it pauses; in VR
  it keeps drawing, as before). Xbox controllers and their rumble worked in the background already.

## 0.2.9

- Force feedback wheels: **Wheel weight** (the steering forces and friction) and **Wheel
  vibration** (bumps, surfaces, impacts), 0-200 % of the game's own, under Controls. DiRT reads a
  changed copy of forcefeedback\devicesetup.xml; the game folder is not changed. The driving
  controls' Test force feedback button tries a wheel's force.
- **Gearbox** for every race (automatic, manual or your profile's), now under Controls (it was the
  direct start's only). DiRT 1 has only these two (no clutch or H-pattern).
- Driving controls: **Wheel rotation** (your wheel's rotation and the one you want in DiRT, e.g.
  540° of 900°: sets the steering's saturation so DiRT reaches full lock there) and **Saved sets**
  (Save as…, Load, Delete: named copies of your bindings, e.g. one for the wheel, one for the
  controller), in both looks.

## 0.2.8

- Controller rumble from the **engine** (stronger as it revs, a pulse at the limiter) and from
  **braking** (stronger with the brake and the speed, a fast pulse when a wheel locks), on top of
  the game's own, as in the sibling mods. Launcher, Controls: Engine rumble (default 40 %) and
  Braking rumble (default 60 %); 0 % turns each off. Only the controller you drive with gets it
  (its input moved in the last 20 s: DiRT also rumbles a controller nobody uses), and it stops
  when the race pauses or ends.
- It reads the car straight from the game (engine speed and the car's top, throttle, brake, speed,
  the wheels' speeds): DiRT's telemetry setting is not needed and not changed, so SimHub or a
  motion rig keep it as they have it.
- Development: tools/rumble-check.ps1 (the virtual pad drives, brakes hard; a control run with
  both off); the test pad takes a left trigger.

## 0.2.7

- Race HUD: **follows your view** (on: it stays at the same place ahead of your eyes wherever you
  look; off, the default: fixed in the cockpit as before), and **which parts it shows**: gauges,
  track map, time/lap/position, progress bar, pace note arrows, damage, proximity arrows, race ID
  panel. DiRT reads its HUD layout from a copy without the hidden parts (the game folder is not
  changed), from the next race.
- Frame rate display: **stays fixed in place** (on by default: up and to the left of where you sit,
  like the HUD, so you look at it when you want it; off: in the corner of your view as before).
- Both "follows your view" and "fixed in place" are also in the in-game panel (Tab or Back), live.
- Development: tools/hud-check.ps1 checks both placements in xr-sim's captures (each layer's space,
  head forward and turned) and that the HUD draws nothing with every part hidden.

## 0.2.6

- Direct start: **Difficulty** (DiRT's own, or Rookie, Clubman, Amateur, Pro-Am, Pro) and
  **Gearbox** (your profile's, Automatic, Manual). The difficulty is set as DiRT's own difficulty
  screen sets it (the field's pace and how much damage hurts); the gearbox is for that race only and
  your profile's setting is not changed. DiRT 1 has no choice of opponent count, driving assists,
  weather or time of day for a race (each track has its own), so the launcher offers none.
- Development: tools/direct-options-check.ps1 checks both in the game: Automatic shifts up and
  Manual stays in 1st (DiRT's UDP telemetry, throttle held), and the field is faster at Pro than at
  Rookie (19 % in the passing run).

## 0.2.5

- Your co-driver (and driver) keep their full detail when you look at them in VR. DiRT hands
  the in-car characters their detail from a budget ranked by their size on the game's own
  forward-looking screen, so a co-driver beside you mostly got a coarse model. It also drew a
  character's detailed model only inside that forward view. In 3D your own crew now always has its
  best model, as does any character within 30 m (until 40 m), and the characters are drawn for
  your head's view, as the cars and the trackside detail are. DiRT still leaves out your driver's
  body in the dashboard view, as it always has.
- Development: tools/car-check.ps1 -Rally [-StartView dashboard] runs a rally raid (Otay Valley,
  VW Touareg, driver and co-driver) with the head sweeping round and checks that the crew, whenever
  in an eye's view, is drawn at its best model; with the fix off (-Control) it fails (the co-driver
  is below its best model every time).

## 0.2.4

- Opponent cars no longer vanish beside or behind you. The 0.2.2 fix covered only how detailed
  each car is, not whether it is drawn: DiRT also shows or hides each car once a frame with its own
  camera's view, which looks ahead, and both eyes draw what that pass kept. In 3D that test now uses
  your head's view (wide enough for both eyes, as the trackside detail has since 0.2.1).
- Opponents within 30 m keep their best model (until 40 m away) instead of changing detail at
  random. DiRT also limits how many cars may have each level of detail; in the cockpit only one
  car may have the third level, the others drop to the fourth or fifth, so in a pack the better
  model jumped from car to car. Farther cars still follow their distance. As in DiRT2VR and GRID2VR.
- The frame rate display (Ctrl+F) also shows the GPU: how busy it is (Windows' GPU engine counters,
  the busiest graphics card, all programs) and its time for the game's frame (from the frame's first
  to its last command on the GPU, so it includes any time the GPU waits for the game). Set
  DIRT1VR_GPU_TIMER=0 to leave the GPU frame time out.
- Development: tools/car-check.ps1 drives a full CORR field in the simulated headset with the head
  sweeping round, and checks for every frame and eye that the opponents in view are drawn and that
  those within 28 m have their best model; with the fixes off (-Control) it must fail.

## 0.2.3

- Fixed: with the installed launcher (Setup), the Driving controls dialog could not read
  controllers ("Controller capture is not installed"): Setup left out the launcher's controller
  capture, driving_input.dll (the zip had it). Setup now installs every file of the package, and
  the package check installs Setup into a test folder, compares it file by file with the package
  and opens the installed launcher's Driving controls dialog (both looks), which must read
  controllers.

## 0.2.2

- Opponent cars no longer disappear beside or behind you, nor change detail as you turn your head.
  DiRT chose each car's model once a frame for its own camera, which looks ahead: a car beside you
  was taken as out of view and given its coarsest model or none (the log of a race shows it at the
  coarsest at 12 m), and one at the edge of the view got a coarser one. In 3D each car's model now
  follows only its distance from you, whichever way you look.
- Direct start now starts the race against the field. It used to start the single race's first
  session, the shakedown, alone on the track; the opponents only came after it, through the
  service area.
- Direct start: Exit in the race's pause menu (Retire? Yes) and Quit on the results screen quit
  DiRT, after its usual profile save, so the launcher puts the game folder back. Before, they went
  to Rally World.
- Driving controls: every connected controller is listed, also one switched on or plugged in
  while the dialog is open (and a Refresh devices button). A Live input panel shows the chosen
  device's axes, buttons and hats as you use them, with a rumble or force feedback test, and an
  action's row lights up while its bound control is pressed or moved. In both launcher looks.

## 0.2.1

- Trackside detail all around: buildings, trees, tyre walls and crowds no longer disappear when you
  look to the side or back in the cockpit. DiRT picks what to draw once a frame for its own camera,
  which looks ahead of the car; in 3D it now picks for where your head looks, wide enough for both
  eyes. Launcher option (VR view, on by default); about the same frame time.
- The VR settings panel works on an Xbox controller: Back (View) opens it (choose another button,
  or none, in Controls), D-pad or left stick chooses and changes (hold to go faster), A saves, B
  cancels, X or Y puts a setting back to its default. The game does not see the panel button, nor
  the panel's buttons and left stick while it is open. Up/Down also repeat when held.
- The game folder is always put back when DiRT exits, even if the launcher was closed first. Closing
  the launcher during a session now hides it until DiRT exits and the files are back; and a small
  restore guard (DiRT1VR.exe --guard, no window) puts them back itself if the launcher was killed or
  crashed. Before, closing the launcher mid-session left d3d9.dll, the 4 GB patch and the session's
  controller map in the game folder until the next launch or Restore original files.

## 0.2.0

- Fixed: with Diagnostic logging on (Setup), VR races stayed on the virtual screen and the VR key
  (F9) did nothing. Diagnostic logging turned on a renderer probe that switches the 3D off; it now
  only applies to sessions on the monitor, and the VR key logs why when a session has no 3D.
- Direct start no longer presses keys through DiRT's menus. The mod sets the race up in DiRT itself,
  the way Rally World's single race screen does (discipline, track, car, laps), and DiRT goes from
  its start straight to the race: no title screen, main menu, Rally World or service area, about
  20 seconds from launch to the car. DiRT reads its menu flow from a changed copy in the session's
  log folder; no game file is changed. When something does not match (another DiRT.exe, a choice
  that is not in DiRT's single race), DiRT starts at its menus as usual and the log says why.

## 0.1.9

- Direct start reads the events your save has unlocked straight from DiRT's save and game database:
  no more starting DiRT to read them, and the lists follow the save (more after you win events).
  The tick is available as soon as a game folder with a save is chosen. Reading them in DiRT stays
  only as a fallback (Read the events in DiRT), and every failure there now says why in the launcher
  (it used to leave DiRT waiting at its title screen when its window was not in front).
- Game profiles (Drive page): keep several DiRT careers. New profile… makes a copy of DiRT's save,
  the same save with every car, track and championship unlocked, or a new career. Use this profile
  puts one into DiRT while it is closed; the save DiRT had goes back into its own profile, a backup
  is made first and Undo puts it back. Delete moves a profile to the Recycle Bin. DiRT's own save
  is only changed by Use and Undo.
- Direct start lists show the game's own names (San Ysidro Mountains, Fiat 131 Abarth).
- The VR settings' profiles section is now called Settings profiles.

## 0.1.8

- The launcher is now a WPF window (the same five pages, footer and Simple view; sharper on high-DPI
  screens, follows Windows high contrast). The WinForms launcher stays as Classic: Setup →
  Launcher → Look switches from the next start, and `DiRT1VR.exe --classic` / `--modern` picks one
  for a single start. If the new window cannot open, the Classic one does
  (`logs\launcher-wpf-error.txt` says why). Screenshots: `docs/launcher/wpf/`.
- The launcher's logic is a shared library (DiRT1VR.Core) under both looks; the single-file
  launcher is compressed (about 75 MB instead of 116 MB).

## 0.1.7

- Races start in the helmet view again by default (launcher: VR view → Cockpit view; Dashboard is
  still there). A launcher that had the 0.1.5/0.1.6 default (Dashboard) moves to Helmet once.
- New launcher look and layout: five pages (Drive, VR, HUD & screens, Controls, Setup) under
  numbered tabs, with Launch VR, Launch and the status always at the bottom; Simple view is one page
  of its own. Poster-style colours (cream, ink, red; after the "Constructivism" style of
  jbl2024/interfaces), heavier headings and buttons. Ctrl+1..5 / Ctrl+Tab change the page, F1 opens
  Help. Windows high contrast keeps the system colours. Restore original files shows only when an
  earlier session left files to put back.
- Driving controls (launcher, Controls → Set up…): bind a wheel, pedals, shifter, Xbox controller
  or keys to DiRT's driving actions, one by one or with a wizard. Each launch writes them into
  DiRT's controller maps (over the game's own map for that device, so actions you leave alone
  stay as they are) and puts the game's files back afterwards.
- Direct start (launcher): straight from the title screen into a Rally World single race you
  pick (discipline, country, track, car class, car, laps). DiRT 1 has no start option for this, so
  the mod walks the menus itself (title, main menu, Rally World, each list by its name) in about a
  minute; the lists come from your save (Read my Rally World lists). In VR and on the monitor.

## 0.1.6

- Controller rumble strength (launcher, Controls): 100-400 % of the game's own rumble, which is
  weak on an Xbox controller; weak rumble gets stronger, full stays full. In VR and on the monitor.
- Telemetry (launcher): turns on DiRT's own UDP telemetry for motion rigs and dashboards (SimHub)
  and sets its address, port and detail; the game has no menu for it. It is the game's setting
  (`<motion>` in hardware_settings_config.xml), kept between sessions, in VR and on the monitor.
- `DiRT1VR.exe --launch` takes `--set <Setting>=<value>` (a launcher setting for that session
  only). The end-to-end test uses it to reach the same race every time (intro on, a chosen
  cockpit view) without touching the player's settings.
- Helmet view: the steering wheel rim is no longer black (invisible) in the left eye. The game's
  screen-space sun shadow mask rebuilt positions with a centred field of view; each eye now gets
  its own, so cockpit shadows sit in the same place in both eyes (they were shifted sideways in
  both, most in the left). Found with an apitrace capture of car "sil" on xr-sim. Test-build tools
  for it (`DIRT1VR_APITRACE`) and for the direct stage start's menus.

## 0.1.5

- When DiRT crashes, its log gets the crash (where, the registers, the game's call stack) and the
  session's log folder a crash report (DiRT-<process>.dmp, a few tens of MB; the newest 3 are
  kept). The launcher says where it is when the game closes.
- 3D screenshots: Ctrl+F12 in the cockpit saves both eyes side by side as a PNG in
  Pictures\DiRT 1 VR (the key can be changed under Controls).
- Settings profiles (launcher, Profiles): save the VR settings under a name, load, delete, import
  and export them as .json. Simple view (next to Launch): only the game folder, runtime, VR
  resolution, HUD distance and Launch.
- Skip the intro movie (launcher, on by default): DiRT starts at its title screen, in VR and on
  the monitor; no game file is changed. DiRT keeps rendering in VR when its window loses focus
  (checked by the end-to-end test's new -FocusLoss step).
- tools\publish-release.ps1 makes the GitHub release from a verified package (a dry run unless
  -Publish; -Experimental makes a pre-release).
- Races start in the dashboard view by default (launcher: VR view → Cockpit view; Helmet is still
  there). In the helmet view the left eye of a headset with a wide outer view (Quest: left tangent
  -1.38) can miss the steering wheel and show the driver's arms in another pose; the dashboard
  view shows the wheel in both eyes. Narrowing the left eye's outer edge to about -1.0 or widening
  its inner edge to 2.0 also brings the wheel back, but levelling its projection offset does not:
  the cause is still open.

## 0.1.4

- F9 switches the race between 3D and the flat screen (and back), like the other VR mods' VR key.
  `DIRT1VR_VR_KEY` sets another virtual-key code, 0 none.
- The game window on the monitor shows the game again in VR (it stayed black: windowed D3D9On12
  Present does not reach it, so the picture goes through a DXGI swap chain, as in rFactor1VR;
  `DIRT1VR_WINDOW_PRESENT=0` turns that off). In 3D it mirrors the left eye; launcher option
  "Game window in 3D shows": left eye, right eye or both eyes (`DIRT1VR_MIRROR` 1, 0, 2).
- Launcher layout: sections (Game, VR runtime, VR view, Race HUD, Menu screen, Seat positions,
  Controls, Logs) collapse by their heading and stay as you left them; the window is resizable and
  scrolls, and keeps its size; distances, widths and the resolution are sliders showing their
  value (the mouse wheel moves a slider only once you clicked it, otherwise it scrolls); every
  setting has a tooltip; Restore defaults; Open logs opens the newest session's log folder.
- Session logs are cleaned up: before a session the launcher removes the oldest session log
  folders (the newest 5 always stay, older ones for 30 days, at most 20). Launcher option
  "Diagnostic logging" (off by default) adds the game's scene and camera calls to the renderer log.
- Updates: the launcher's Updates section checks the GitHub releases of preseznik/DiRT1VR (at
  startup, optional; Experimental releases optional), downloads the newest release's Setup,
  verifies its SHA-256 against the release and starts it. Help / About shows the version and
  commit, links, the instructions (keys) and What's new; What's new opens once after an update.
- Rebindable controls: the launcher's Controls section sets the recentre, VR settings panel,
  3D / flat screen and frame rate keys (click, then press the key, with Ctrl, Alt or Shift), and a
  controller or wheel button that recentres too (Set…, then press it; found again by the device's
  name). The key help follows the bindings. Renderer: `DIRT1VR_VR_MODS`, `DIRT1VR_FPS_KEY`,
  `DIRT1VR_FPS_MODS`, `DIRT1VR_RECENTER_BUTTON="<device>|<button>"`.
- Menu screen: height (above or below eye level), curve (0 % flat to 100 %, bent around you;
  needs a runtime with curved layers, XR_KHR_composition_layer_cylinder: SteamVR, VDXR, Oculus; flat
  otherwise) and "turns after you" (when you look more than 30 degrees away, the screen follows
  your view). In the launcher and in the VR settings panel (Tab). `DIRT1VR_SCREEN_CM` takes
  distance,width,height,curve %; `DIRT1VR_SCREEN_FOLLOW=1`.
- OpenXR add-ons: the launcher's VR runtime section lists the implicit OpenXR API layers that load
  into 32-bit games (ReShade, OBS Mirror, OpenKneeboard, capture tools…; known troublemakers
  marked) and turns any of them off for DiRT only (the layer's own `DISABLE_…` variable). When VR
  does not start, the launcher's message names the add-ons that were loaded. The renderer log
  lists the API layers OpenXR offered.
- Game folder detection: Steam libraries (libraryfolders.vdf), installed programs (a DiRT entry
  that is not DiRT 2/3/4, Rally or Showdown), Program Files\Codemasters and X:\Games; every
  install found is in the game folder's list. Setup stops while the launcher is open, and before an
  update puts back what an unfinished session left in the game folder (or asks you to).
- Docs: README Controls, Settings, "If something goes wrong" and Licences sections; the
  launcher's Instructions have the troubleshooting steps. The zip and Setup ship
  `licenses\` (MinHook, OpenXR loader with JsonCpp, .NET runtime; THIRD-PARTY-NOTICES.txt).
- Tests: `tools\verify-package.ps1` (run by package.ps1) checks the zip's files and licences, that
  the renderer is 32-bit without the test hooks, the CHANGELOG section and `SHA256SUMS-<version>.txt`.
  `tools\e2e-launch.ps1` runs the packaged launcher's `--launch` on xr-sim and checks VR start,
  the picture and a clean restore; `-Race` drives into a race (test renderer in a copy of the
  package) and checks stereo frames with the HUD layer.
- Render options (VR view): Field of view 70–100 % (the view's tangents and the eye images shrink
  together, edges black; `DIRT1VR_FOV_PERCENT`), Antialiasing for VR sessions (the game's
  setting, off, 2x, 4x: the game's MSAA levels are set for the session, journalled and put back),
  and the last session's recommended and drawn eye size.
- Keep the horizon level when recentring: launcher option, on by default (yaw only, as before).
  Off, Ctrl+Delete also takes the head's pitch and roll (`DIRT1VR_LEVEL_HORIZON=0`).
- Known issue (from 0.1.3): in the helmet view the left eye can miss the steering wheel. The
  update check reports that the release feed is not public while the repository is private.

## 0.1.3

- 3D only in the car: in a race the scene is drawn per eye when the camera is in or on the player's
  car (helmet, dashboard, bonnet, bumper). The chase cameras, the pre-race flybys and the replays'
  trackside cameras are shown on the flat virtual screen ahead of you, as the menus are. The log
  names each change ("camera in the car" / "outside the car"). Launcher option "3D outside the
  cockpit too" (`DIRT1VR_STEREO_OUTSIDE=1`) keeps them per eye.
- Races start in the cockpit (helmet) view in VR: launcher option "Start races in the cockpit
  view", on by default (`DIRT1VR_COCKPIT_START=0` turns it off). Only the race start's lookup of the
  saved view is answered with the helmet view; the game's own setting is left as it is.
- Steady cockpit camera: in the car, the game's head-cam body and head movement, G-force lean and
  shake no longer move your eyes inside the car; the view follows the car body and the headset
  alone moves you. Launcher option "Steady cockpit camera", on by default
  (`DIRT1VR_STEADY_COCKPIT=0` gives the game's motion back).
- Shadows drawn once a frame: the second eye uses the shadow maps the first eye drew (the cascades
  are fitted to the same camera for both). `DIRT1VR_SHADOWS_ONCE=0` draws them per eye again. The
  log gives the eye passes' time every 600 frames.
- Frame rate display in the headset: Ctrl+F in the game, or on from the start with the launcher's
  new option (`DIRT1VR_FPS=1`). Shows frames per second, the average and worst frame time, the
  game's and the mod's work per frame and, in the cockpit, both eye passes.
- Seat positions per car: the seat (from the VR settings panel or Ctrl + numpad) is saved for the
  car you are driving, and a car without its own seat uses the seat for all cars. The panel's
  heading names the car. The launcher lists the saved seats and resets them (selected or all).
  Stored in `%LOCALAPPDATA%\DiRT1VR\seats.txt`; an older `seat.txt` becomes the seat for all cars.
- Large Address Aware in VR: the launcher sets the flag on DiRT.exe for a VR session (4 GB of
  address space instead of 2 GB) and clears it again afterwards; the session journal records it, so
  Restore original files also puts the original DiRT.exe back after a crash. Launcher option, on by
  default. The renderer log names the address space.
- Known issue: in the helmet view the left eye can miss the steering wheel and show the driver's
  hands differently from the right eye (the dashboard view is fine). Under investigation.

## 0.1.2

- Fix: shadows followed the headset. Each eye fitted the sun's shadow cascades to its own
  head-tracked view, so shadows swam and came and went as the head turned. The cascades are now
  fitted to the game's own camera, widened to both eyes' field of view, and the shadow receivers
  still use each eye's camera (`DIRT1VR_SHADOWS=0` gives the old behaviour).
- Fix: opponents beside or behind the car dropped to the lowest detail. The game picks each car's
  level of detail only for cars inside its own forward view; in VR the choice now goes by distance
  alone (`DIRT1VR_CAR_LOD=0` gives the old behaviour).
- The race HUD is further away by default: 2 m ahead, 2 m wide, 10 cm below eye level (was 1 m,
  1 m, 5 cm: the same apparent size, at a more comfortable focus distance).
- In-game VR settings panel: Tab, in a race or in the menus, shows a panel in front of you with the
  seat (sideways, height, forward), the race HUD (distance, width, height) and the menu screen
  (distance, width). Up/Down choose, Left/Right change live (hold for faster), Backspace resets one,
  Enter or Tab saves, Esc puts everything back. The game does not see the keys the panel uses.
- Fix: the game's menus in a race (pause, start, results) were drawn flat into both eyes, at no
  depth and through the scene. They now go with the race HUD onto its panel in the cockpit.
- Launcher: race HUD distance, width and height next to the menu screen settings. What the in-game
  panel saves shows up in the launcher after the session.

## 0.1.1

- VR runtime choice in the launcher, as in the other mods: OpenXR (system Default), VDXR, SteamVR,
  Meta Quest Link or Other (a runtime's `.json`, checked to be 32-bit), for DiRT only. SteamVR is
  started first when chosen. Before, DiRT always used the PC's default runtime, so a Reverb G2 on
  SteamVR did not work when VDXR was the default.
- The launcher reports when VR did not start (no headset, runtime error) instead of finishing as if
  all went well.
- `DiRT1VR.exe --launch [--flat] [--game <folder>] [--runtime <choice>] [--runtime-manifest <json>]`
  runs a session without the window; `--runtimes <file>` lists what each runtime choice uses.

## 0.1.0

- Scaffold: `d3d9.dll` proxy with D3D9On12 and OpenXR from rFactor1VR, hash gate for DiRT 1.2.0.0,
  flat virtual screen in the headset, C# launcher that installs the proxy per session and restores
  the game folder afterwards.
- Per-eye stereo in a race: View::Draw runs once per eye with the eye's pose and asymmetric field of
  view on the main camera; a once-per-frame engine wait is skipped in the second eye.
- Headset eye size offered as a display mode (also to the game's Windows display-settings check),
  so the game can render each eye at full resolution.
- In VR the game renders at the headset's eye size without changing its settings; the launcher
  notes the resolution setting before a VR session and puts it back after, in case the game saved
  another.
- Menus in the headset: at the eye size the game still lays its menus and HUD out for its aspect
  setting (16:9), so the menu screen and the HUD panel are shown at that shape instead of stretched
  to the nearly square eye image.
- Installer (Inno Setup 7, per user, Start menu shortcut; uninstall first restores an unfinished
  session) and portable zip, built by `tools\package.ps1`.
- Seat adjustment in a race: Ctrl + numpad 8/2, 4/6, 9/3 moves the eyepoint, Ctrl + numpad 5 resets
  it; kept in `%LOCALAPPDATA%\DiRT1VR\seat.txt`.
- Race HUD on its own panel in the cockpit (`DIRT1VR_HUD_CM=distance,width,drop`) instead of in
  both eye images.
- Fix: DiRT 1 crashed at start on PCs with many display modes (it ran out of hardware-info XML
  nodes); the proxy now offers each resolution once.
- Fix: VR froze when the game window was dragged or resized (the game paused its render thread).
- Developer tools (not in releases): scene probe (DIRT1VR_PROBE=1), test-hooks build with a key
  injector, `tools/dev-run.ps1` for xr-sim runs, Present stall watchdog in the log.
