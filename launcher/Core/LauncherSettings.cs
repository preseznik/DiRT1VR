using System.Text.Json;

namespace DiRT1VR;

internal sealed class LauncherSettings
{
    public string? GameFolder { get; set; }
    public int EyePercent { get; set; } = 100;
    public int ScreenDistanceCm { get; set; } = 220;
    public int ScreenWidthCm { get; set; } = 280;
    public int ScreenHeightCm { get; set; }
    public int ScreenCurvePercent { get; set; }
    public bool ScreenFollow { get; set; }
    // VR antialiasing: -1 the game's own setting, 0 off, 2, 4 (MSAA for the session only).
    public int Msaa { get; set; } = -1;
    public string VrQuality { get; set; } = ""; // a GraphicsQuality preset for VR sessions; "": the game's own settings
    // Monitor video (MonitorVideo.cs; Launch, not VR): "" / 0 / -1 keep the game's own setting.
    public string MonitorResolution { get; set; } = ""; // "1920x1080"
    public int MonitorRefresh { get; set; }             // Hz
    public string MonitorDisplay { get; set; } = "";    // "fullscreen" or "window"
    public string MonitorVsync { get; set; } = "";      // "on" or "off"
    public int MonitorMsaa { get; set; } = -1;          // 0 off, 2, 4
    public string MonitorQuality { get; set; } = "";    // DiRT's low, medium, high, ultra
    // Field of view, percent of the headset's (70..100): less is drawn at the edges, faster.
    public int FovPercent { get; set; } = 100;
    public int NearCm { get; set; } = 5; // VR: the cockpit's near plane (2-9 cm; 10: DiRT's own 9.5 cm)
    // Controller rumble strength, percent of the game's own (100..400).
    public int RumblePercent { get; set; } = 100;
    // Rumble from the engine (its revs, and the limiter) and from braking (and wheel locks), percent
    // (0..100, 0 off), added to the game's own on the controller you drive with.
    public int RumbleEngine { get; set; } = 40;
    public int RumbleBraking { get; set; } = 60;
    // Names of implicit OpenXR API layers turned off for DiRT (by their DISABLE_ variable).
    public List<string> DisabledLayers { get; set; } = [];
    public int HudDistanceCm { get; set; } = 200;
    public int HudWidthCm { get; set; } = 200;
    public int HudHeightCm { get; set; } = -10;
    public bool StereoOutside { get; set; }
    public bool CockpitStart { get; set; } = true;
    // The cockpit view races start in: "head-cam" (the helmet view, default again since 0.1.7) or
    // "dashboard".
    public string StartView { get; set; } = "head-cam";
    public bool SteadyCockpit { get; set; } = true;
    public bool HideDriver { get; set; }   // VR: the player's driver is not drawn
    public bool HideCodriver { get; set; } // VR: the co-driver is not drawn
    public bool SharpVr { get; set; } = true; // VR: without the game's depth of field and motion blur
    public bool NoBloomVr { get; set; } // VR: without the game's bloom (FinalMix bloomAmount 0)
    public bool FpsDisplay { get; set; }
    public bool FpsFixed { get; set; } = true; // the frame rate display stays fixed in place (else it follows your view)
    public bool HudFollow { get; set; }        // the race HUD follows your view (else fixed in the cockpit)
    public List<string> HudHidden { get; set; } = []; // the race HUD's parts left out (HudParts ids)
    // The race HUD's parts (DiRT's Osd\config.xml interfaces; the renderer's osd_parts.cpp): id, label, tooltip.
    public static readonly (string Id, string Label, string Tip)[] HudParts =
    [
        ("gauges", "Gauges", "Rev counter, speed and gear (not shown in the cockpit views anyway: the car's own dials are)."),
        ("map", "Track map", "The map of the track and where everyone is."),
        ("times", "Time, lap and position", "The time, lap and position (TIME, LAP, POS) and the split times."),
        ("raceid", "Race ID panel", "DiRT's own race ID panel (event and driver details)."),
        ("progress", "Progress bar", "How far along the stage you are."),
        ("pacenotes", "Pace note arrows", "The co-driver's corner arrows (you still hear the calls)."),
        ("damage", "Damage", "The damage display."),
        ("arrows", "Proximity arrows", "The arrows for cars beside and behind you."),
    ];
    public bool LevelHorizon { get; set; } = true;
    public int Mirror { get; set; } = 1; // the game window in 3D: 0 right eye, 1 left eye, 2 both
    public bool Diagnostics { get; set; }
    // The VR shortcuts (virtual-key codes; modifiers Ctrl 1, Alt 2, Shift 4) and the recentre button.
    public int RecenterKey { get; set; } = 0x2E; // Delete
    public int RecenterMods { get; set; } = 1;
    public int PanelKey { get; set; } = 0x09; // Tab
    public int PanelPadButton { get; set; } = 0x20; // Xbox controller Back (View); an XINPUT_GAMEPAD_* mask, 0 none
    public int VrKey { get; set; } = 0x78; // F9
    public int VrMods { get; set; }
    public int FpsKey { get; set; } = 0x46; // F
    public int ShotKey { get; set; } = 0x7B; // F12
    public int ShotMods { get; set; } = 1;
    public int FpsMods { get; set; } = 1;
    public string? RecenterDevice { get; set; }
    public int RecenterButton { get; set; }
    public string? VrDevice { get; set; } // a controller's or wheel's button that switches the race between 3D and flat
    public int VrButton { get; set; }

    public Dictionary<string, string> RendererEnvironment()
    {
        static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var environment = new Dictionary<string, string>
        {
            ["DIRT1VR_RECENTER_KEY"] = Number(RecenterKey), ["DIRT1VR_RECENTER_MODS"] = Number(RecenterMods),
            ["DIRT1VR_PANEL_KEY"] = Number(PanelKey), ["DIRT1VR_PANEL_PAD"] = Number(PanelPadButton),
            ["DIRT1VR_VR_KEY"] = Number(VrKey), ["DIRT1VR_VR_MODS"] = Number(VrMods),
            ["DIRT1VR_FPS_KEY"] = Number(FpsKey), ["DIRT1VR_FPS_MODS"] = Number(FpsMods),
            ["DIRT1VR_SHOT_KEY"] = Number(ShotKey), ["DIRT1VR_SHOT_MODS"] = Number(ShotMods),
        };
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        environment["DIRT1VR_SCREEN_CM"] = string.Create(invariant, $"{ScreenDistanceCm},{ScreenWidthCm},{ScreenHeightCm},{ScreenCurvePercent}");
        environment["DIRT1VR_SCREEN_FOLLOW"] = ScreenFollow ? "1" : "0";
        environment["DIRT1VR_HUD_FOLLOW"] = HudFollow ? "1" : "0";
        environment["DIRT1VR_FPS_FIXED"] = FpsFixed ? "1" : "0";
        var hidden = HudParts.Where(p => HudHidden.Contains(p.Id)).Select(p => p.Id).ToList();
        if (hidden.Count > 0) environment["DIRT1VR_HUD_HIDE"] = string.Join(",", hidden);
        environment["DIRT1VR_SKIP_INTRO"] = SkipIntro ? "1" : "0";
        environment["DIRT1VR_BACKGROUND_PLAY"] = BackgroundPlay ? "1" : "0";
        environment["DIRT1VR_PHOTO_MODE"] = PhotoMode ? "1" : "0";
        environment["DIRT1VR_PHOTO_JPEG"] = PhotoJpeg ? "1" : "0";
        environment["DIRT1VR_PHOTO_CROSS"] = PhotoCross ? "1" : "0";
        NeuralRendering.Add(environment, this);
        environment["DIRT1VR_CULL_HEAD"] = DetailAllAround ? "1" : "0";
        environment["DIRT1VR_HIDE_DRIVER"] = HideDriver ? "1" : "0";
        environment["DIRT1VR_HIDE_CODRIVER"] = HideCodriver ? "1" : "0";
        environment["DIRT1VR_NO_POST_BLUR"] = SharpVr ? "1" : "0";
        environment["DIRT1VR_NO_BLOOM"] = NoBloomVr ? "1" : "0";
        environment["DIRT1VR_START_VIEW"] = StartView == "dashboard" ? "dashboard" : "head-cam";
        environment["DIRT1VR_FOV_PERCENT"] = Number(Math.Clamp(FovPercent, 70, 100));
        environment["DIRT1VR_NEAR_CM"] = NearCm is >= 2 and <= 9 ? Number(NearCm) : "0";
        // The VR quality (GameSession writes it into the game's settings for the session) and its key,
        // which the renderer copies into its performance summary (Recommend for this PC).
        if (GraphicsQuality.Find(VrQuality) is { } quality) environment["DIRT1VR_VR_QUALITY"] = quality.Id;
        environment["DIRT1VR_QUALITY_KEY"] = GraphicsQuality.Key(this);
        environment["DIRT1VR_RUMBLE"] = Number(Math.Clamp(RumblePercent, 100, 400));
        environment["DIRT1VR_RUMBLE_ENGINE"] = Number(Math.Clamp(RumbleEngine, 0, 100));
        environment["DIRT1VR_RUMBLE_BRAKING"] = Number(Math.Clamp(RumbleBraking, 0, 100));
        if (DirectStart && DirectStartChoice.Split('|') is { Length: 5 } parts && parts.All(p => p.Length > 0))
        {
            environment["DIRT1VR_DIRECT_START"] = DirectStartChoice + "|" + Number(Math.Clamp(DirectStartLaps, 1, 5));
            environment["DIRT1VR_DIRECT_MODE"] = DirectStartModeId;
            if (DirectStartDifficulty is >= 1 and <= 5 && DirectStartModeId == "race") environment["DIRT1VR_DIRECT_DIFFICULTY"] = Number(DirectStartDifficulty);
        }
        if (Gearbox is "auto" or "manual") environment["DIRT1VR_GEARBOX"] = Gearbox;
        environment["DIRT1VR_FFB_WEIGHT"] = Number(Math.Clamp(FfbWeight, 0, 200));
        environment["DIRT1VR_FFB_EFFECTS"] = Number(Math.Clamp(FfbEffects, 0, 200));
        foreach (var (name, value) in VrApiLayers.Environment(DisabledLayers)) environment[name] = value;
        if (!string.IsNullOrEmpty(RecenterDevice) && RecenterButton is >= 1 and <= 32)
            environment["DIRT1VR_RECENTER_BUTTON"] = $"{RecenterDevice}|{Number(RecenterButton)}";
        if (!string.IsNullOrEmpty(VrDevice) && VrButton is >= 1 and <= 32)
            environment["DIRT1VR_VR_BUTTON"] = $"{VrDevice}|{Number(VrButton)}";
        return environment;
    }
    public bool LargeAddressAware { get; set; } = true;
    public bool BackgroundPlay { get; set; } = true; // keeps racing behind other windows (background_play.cpp)
    // Photo Mode (photo_mode.cpp): a free camera in a paused race; photos in Pictures\DiRT 1 VR, VR ones
    // both eyes side by side (cross-eyed: the right eye on the left), as JPEG (100 %) or PNG.
    public bool PhotoMode { get; set; } = true;
    public bool PhotoJpeg { get; set; } = true;
    public bool PhotoCross { get; set; }
    // DLSS 5 neural rendering (monitor sessions; NeuralRendering.cs): the folder with the player's
    // nvngx_dlssnr.dll, and the look (as DiRT2VR's: percentages, style 1 Natural / 0 Standard / 2 Cinematic).
    public string? NeuralRuntimeFolder { get; set; }
    public bool NeuralWhileDriving { get; set; }
    public int NeuralStyle { get; set; } = 1;
    public int NeuralStrength { get; set; } = 100;
    public int NeuralTone { get; set; } = 100;
    public int NeuralDetail { get; set; } = 100;
    public int NeuralPasses { get; set; } = 1;
    public int NeuralMix { get; set; } = 100;
    public int NeuralResolution { get; set; } = 100;
    public int NeuralFoveation { get; set; }
    public bool SkipIntro { get; set; } = true; // the intro movie at start (no game file is changed)
    public bool DetailAllAround { get; set; } = true; // VR: trackside objects chosen for where the head looks, not the game's forward view
    // Direct start: the mod sets this Rally World single race up in DiRT and starts it (discipline|country|track|class|car).
    public bool DirectStart { get; set; }
    public string DirectStartEvent { get; set; } = "";
    public int DirectStartLaps { get; set; } = 3;
    public int DirectStartDifficulty { get; set; } // 1 Rookie .. 5 Pro (DiRT's database ids); 0: DiRT's own
    // What the direct start starts: "race" (Rally World's single race against the field), "practice"
    // (the same event's shakedown, alone on the track) or "timetrial" (Rally World's Time Trial:
    // alone against the clock, rally stages and hill climbs too; its own choice of event).
    public string DirectStartMode { get; set; } = "race";
    public string DirectStartTimeTrialEvent { get; set; } = "";
    public static readonly (string Value, string Label)[] DirectStartModes = [("race", "Race (against the field)"), ("practice", "Practice (the event's shakedown, alone)"), ("timetrial", "Time trial (alone against the clock)")];
    [System.Text.Json.Serialization.JsonIgnore]
    public string DirectStartModeId => DirectStartMode is "practice" or "timetrial" ? DirectStartMode : "race";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool TimeTrial => DirectStartModeId == "timetrial";
    // The chosen event for the mode (a time trial keeps its own).
    [System.Text.Json.Serialization.JsonIgnore]
    public string DirectStartChoice
    {
        get => TimeTrial ? DirectStartTimeTrialEvent : DirectStartEvent;
        set { if (TimeTrial) DirectStartTimeTrialEvent = value; else DirectStartEvent = value; }
    }
    // The gearbox for every race (DiRT 1: automatic or manual), "": the profile's own.
    public string Gearbox { get; set; } = "";
    // Force feedback wheel: weight (steering forces, friction) and vibration (effects), percent of the game's (0..200).
    public int FfbWeight { get; set; } = 100;
    public int FfbEffects { get; set; } = 100;
    // The direct start's choices (and the gearbox's): (value, label), the first being DiRT's own.
    public static readonly (int Value, string Label)[] Difficulties =
        [(0, "DiRT's own"), (1, "Rookie"), (2, "Clubman"), (3, "Amateur"), (4, "Pro-Am"), (5, "Pro")];
    public static readonly (string Value, string Label)[] Gearboxes = [("", "Your profile's"), ("auto", "Automatic"), ("manual", "Manual")];
    public bool SimpleView { get; set; } // the launcher shows only the game folder, runtime, resolution, HUD distance and Launch
    public string Runtime { get; set; } = OpenXrRuntimes.Default;
    public string? OtherRuntimeManifest { get; set; }
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public List<string> CollapsedSections { get; set; } = [];
    public int LauncherPage { get; set; } // the page (tab) shown last
    public bool CheckUpdatesAtStartup { get; set; } = true;
    public string LauncherUi { get; set; } = "modern"; // "modern" (WPF) or "classic" (WinForms): the launcher's look from its next start
    public bool ExperimentalUpdates { get; set; }
    public string? LastVersion { get; set; } // the launcher version that last ran: What's new after an update

    // Back to the defaults of every VR setting (not the game folder, the runtime or the window).
    public void RestoreDefaults() => CopyVrSettings(new LauncherSettings());

    // The VR settings a settings profile holds: everything but the game folder, the runtime, the
    // OpenXR add-ons, the window and the update choices (those belong to this PC).
    public void CopyVrSettings(LauncherSettings from)
    {
        EyePercent = from.EyePercent;
        ScreenDistanceCm = from.ScreenDistanceCm;
        ScreenWidthCm = from.ScreenWidthCm;
        ScreenHeightCm = from.ScreenHeightCm;
        ScreenCurvePercent = from.ScreenCurvePercent;
        ScreenFollow = from.ScreenFollow;
        Msaa = from.Msaa;
        VrQuality = from.VrQuality;
        MonitorResolution = from.MonitorResolution;
        MonitorRefresh = from.MonitorRefresh;
        MonitorDisplay = from.MonitorDisplay;
        MonitorVsync = from.MonitorVsync;
        MonitorMsaa = from.MonitorMsaa;
        MonitorQuality = from.MonitorQuality;
        FovPercent = from.FovPercent;
        NearCm = from.NearCm;
        RumblePercent = from.RumblePercent;
        RumbleEngine = from.RumbleEngine;
        Gearbox = from.Gearbox;
        FfbWeight = from.FfbWeight;
        FfbEffects = from.FfbEffects;
        RumbleBraking = from.RumbleBraking;
        HudDistanceCm = from.HudDistanceCm;
        HudWidthCm = from.HudWidthCm;
        HudHeightCm = from.HudHeightCm;
        StereoOutside = from.StereoOutside;
        CockpitStart = from.CockpitStart;
        StartView = from.StartView;
        SteadyCockpit = from.SteadyCockpit;
        HideDriver = from.HideDriver;
        HideCodriver = from.HideCodriver;
        SharpVr = from.SharpVr;
        NoBloomVr = from.NoBloomVr;
        FpsDisplay = from.FpsDisplay;
        FpsFixed = from.FpsFixed;
        HudFollow = from.HudFollow;
        HudHidden = [.. from.HudHidden];
        LevelHorizon = from.LevelHorizon;
        Mirror = from.Mirror;
        Diagnostics = from.Diagnostics;
        RecenterKey = from.RecenterKey;
        RecenterMods = from.RecenterMods;
        PanelKey = from.PanelKey;
        PanelPadButton = from.PanelPadButton;
        VrKey = from.VrKey;
        VrMods = from.VrMods;
        FpsKey = from.FpsKey;
        ShotKey = from.ShotKey;
        ShotMods = from.ShotMods;
        FpsMods = from.FpsMods;
        RecenterDevice = from.RecenterDevice;
        RecenterButton = from.RecenterButton;
        VrDevice = from.VrDevice;
        VrButton = from.VrButton;
        LargeAddressAware = from.LargeAddressAware;
        SkipIntro = from.SkipIntro;
        BackgroundPlay = from.BackgroundPlay;
        PhotoMode = from.PhotoMode;
        PhotoJpeg = from.PhotoJpeg;
        PhotoCross = from.PhotoCross;
        NeuralRuntimeFolder = from.NeuralRuntimeFolder;
        NeuralWhileDriving = from.NeuralWhileDriving;
        NeuralStyle = from.NeuralStyle;
        NeuralStrength = from.NeuralStrength;
        NeuralTone = from.NeuralTone;
        NeuralDetail = from.NeuralDetail;
        NeuralPasses = from.NeuralPasses;
        NeuralMix = from.NeuralMix;
        NeuralResolution = from.NeuralResolution;
        NeuralFoveation = from.NeuralFoveation;
        DetailAllAround = from.DetailAllAround;
    }

    private static string PathName => Path.Combine(AppData.Root, "settings.json");

    // What the in-game settings panel saved (Tab in VR), when it is newer than these settings.
    private static string PanelPathName => Path.Combine(Path.GetDirectoryName(PathName)!, "panel.txt");

    public static LauncherSettings Load()
    {
        var settings = new LauncherSettings();
        try
        {
            if (File.Exists(PathName)) settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(PathName)) ?? new();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        // 0.1.5 and 0.1.6 started races in the dashboard view by default only because the helmet
        // view's left eye lost the steering wheel (fixed in 0.1.7): their default goes back to the helmet.
        if (settings.LastVersion is "0.1.5" or "0.1.6" && settings.StartView == "dashboard") settings.StartView = "head-cam";
        settings.MergePanel();
        return settings;
    }

    // True when panel.txt changed something (the caller saves).
    public bool MergePanel()
    {
        try
        {
            if (!File.Exists(PanelPathName)) return false;
            if (File.Exists(PathName) && File.GetLastWriteTimeUtc(PanelPathName) <= File.GetLastWriteTimeUtc(PathName)) return false;
            foreach (var line in File.ReadAllLines(PanelPathName))
            {
                var parts = line.Split('=', 2);
                if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value)) continue;
                switch (parts[0].Trim())
                {
                    case "HudDistanceCm": HudDistanceCm = value; break;
                    case "HudWidthCm": HudWidthCm = value; break;
                    case "HudHeightCm": HudHeightCm = value; break;
                    case "ScreenDistanceCm": ScreenDistanceCm = value; break;
                    case "ScreenWidthCm": ScreenWidthCm = value; break;
                    case "ScreenHeightCm": ScreenHeightCm = value; break;
                    case "ScreenCurvePercent": ScreenCurvePercent = value; break;
                    case "HudFollow": HudFollow = value != 0; break;
                    case "FpsFixed": FpsFixed = value != 0; break;
                }
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        File.WriteAllText(PathName, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
