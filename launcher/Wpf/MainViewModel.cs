using System.Collections.ObjectModel;
using System.Windows.Input;

namespace DiRT1VR.Wpf;

// What the window asks of its view: dialogs and the like.
internal interface ILauncherView
{
    bool Confirm(string question);
    string? OpenFile(string filter, string title, string? folder);
    string? SaveFile(string filter, string name, string title);
    string? PickFolder(string? folder);
    bool EditDrivingControls();
    void ShowAbout(int tab);
    (string Name, ProfileStart Start)? AskNewGameProfile(string name, bool hasSave);
    string? AskText(string question, string text);
    List<CleanupItem>? ChooseCleanup(CleanupPlan plan);
    nint Handle { get; }
}

// A list entry: an id, shown readable.
// One part of the race HUD, ticked when it is shown (LauncherSettings.HudHidden lists those left out).
internal sealed class HudPart(LauncherSettings settings, string id, string label, string tip, Action changed) : System.ComponentModel.INotifyPropertyChanged
{
    public string Label { get; } = label;
    public string Tip { get; } = tip;
    public bool Shown
    {
        get => !settings.HudHidden.Contains(id);
        set
        {
            if (value == Shown) return;
            if (value) settings.HudHidden.Remove(id); else settings.HudHidden.Add(id);
            PropertyChanged?.Invoke(this, new(nameof(Shown)));
            changed();
        }
    }
    public void Refresh() => PropertyChanged?.Invoke(this, new(nameof(Shown)));
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

internal sealed record Choice(string Id, string Label)
{
    public override string ToString() => Label;
}

// An OpenXR add-on that loads into DiRT, with "off for DiRT".
internal sealed class LayerItem(VrApiLayer layer, LauncherSettings settings) : ObservableObject
{
    public string Label => LauncherState.LayerLabel(layer);
    public string Tip => LauncherState.LayerTip(layer);
    public bool Off
    {
        get => settings.DisabledLayers.Contains(layer.Name);
        set
        {
            settings.DisabledLayers.RemoveAll(name => name == layer.Name);
            if (value) settings.DisabledLayers.Add(layer.Name);
            Raise();
        }
    }
}

// The launcher window's state: every setting is the saved settings' own (bound two-way), and the
// actions run the shared Core, as the Classic launcher does.
internal sealed class MainViewModel : ObservableObject
{
    private readonly LauncherSettings s = LauncherSettings.Load();
    private ILauncherView view = null!;
    private GameTelemetry? telemetryRead;
    private List<RallyDiscipline> rallyWorld = [];
    private RallyWorldLists lists = new([], "", false);
    private bool busy, fillingDirectStart;
    private string status = "";

    public MainViewModel()
    {
        OpenXrRuntimes.OtherManifest = s.OtherRuntimeManifest;
        GameFolders = GameInstall.DetectAll();
        gameFolder = s.GameFolder ?? GameFolders.FirstOrDefault() ?? "";
        RuntimeChoices = OpenXrRuntimes.Choices.Select(c => new Choice(c, OpenXrRuntimes.Label(c))).ToList();
        if (!OpenXrRuntimes.Valid(s.Runtime)) s.Runtime = OpenXrRuntimes.Default;
        Layers = new(VrApiLayers.Installed32().Select(layer => new LayerItem(layer, s)));
        HudParts = LauncherSettings.HudParts.Select(p => new HudPart(s, p.Id, p.Label, p.Tip, () => { })).ToList();
        Updates = new UpdatesViewModel(s, () => GameFolder, text => Status = text);

        LaunchVr = new AsyncCommand(() => Launch(vr: true), () => !busy && Check.Known);
        LaunchFlat = new AsyncCommand(() => Launch(vr: false), () => !busy && Check.LooksLikeGame);
        Scan = new AsyncCommand(ReadEvents, () => !busy && Check.LooksLikeGame);
        Restore = new RelayCommand(() => { Status = LauncherState.Restore(GameFolder); Recheck(); }, () => !busy && Check.Pending);
        Defaults = new RelayCommand(RestoreDefaults, () => !busy);
        Browse = new RelayCommand(() => { if (view.PickFolder(GameFolder) is { } picked) GameFolder = picked; });
        BrowseRuntime = new RelayCommand(ChooseRuntimeManifest);
        ResetSelectedSeats = new RelayCommand(() => ResetSeats(SelectedSeats.Select(seat => seat.Car).ToList()), () => SelectedSeats.Count > 0);
        ResetAllSeats = new RelayCommand(() => ResetSeats(SeatPositions.Load().Select(seat => seat.Car).ToList()), () => SeatsListed);
        Recommend = new RelayCommand(RecommendNow);
        UndoQuality = new RelayCommand(() =>
        {
            if (qualityUndo is not { } undo) return;
            qualityUndo = null;
            s.VrQuality = undo.Preset;
            s.EyePercent = undo.Eye;
            QualityStatus = "Undone: the VR quality and resolution are back.";
            Raise(nameof(QualityIndex), nameof(QualityNote), nameof(EyePercent), nameof(CanUndoQuality));
        }, () => qualityUndo is not null);
        SetUpDriving = new RelayCommand(() => { if (view.EditDrivingControls()) Raise(nameof(DrivingSummary)); });
        SetRecenterButton = new AsyncCommand(CaptureRecenterButton);
        SetVrButton = new AsyncCommand(CaptureVrButton);
        ClearVrButton = new RelayCommand(() => { s.VrDevice = null; s.VrButton = 0; RaiseKeys(); }, () => LauncherState.VrDevice(s) is not null);
        StopVr = new RelayCommand(() => Status = GameSession.Request("vr-stop") ? "Stop VR: the headset is let go; DiRT goes on on the monitor." : "No VR session is running.", () => busy && GameSession.RunningVr is not null);
        ToggleVr = new RelayCommand(() => Status = GameSession.Request("vr-toggle") ? "The race switches between 3D and the flat screen." : "No VR session is running.", () => busy && GameSession.RunningVr is not null);
        ClearRecenterButton = new RelayCommand(() => { s.RecenterDevice = null; s.RecenterButton = 0; RaiseKeys(); }, () => LauncherState.RecenterDevice(s) is not null);
        OpenLogs = new RelayCommand(() => { if (LauncherState.OpenLogs() is { } problem) Status = problem; });
        CleanUp = new RelayCommand(() =>
        {
            var plan = Cleanup.Plan(GameFolder);
            if (view.ChooseCleanup(plan) is not { Count: > 0 } chosen) return;
            Status = LauncherState.CleanupDone(Cleanup.Run(chosen, GameFolder));
            Recheck();
        }, () => !busy);
        BrowseNeural = new RelayCommand(() => { if (view.PickFolder(NeuralRuntimeFolder) is { } picked) NeuralRuntimeFolder = picked; });
        OpenPhotos = new RelayCommand(() => { if (LauncherState.OpenPhotos() is { } problem) Status = problem; });
        Help = new RelayCommand(() => view.ShowAbout(0));
        SaveProfile = new RelayCommand(() => Profile(SaveProfileNow), () => SettingsProfiles.ValidName(ProfileName.Trim()));
        LoadProfile = new RelayCommand(() => Profile(LoadProfileNow), () => ProfileExists);
        DeleteProfile = new RelayCommand(() => Profile(DeleteProfileNow), () => ProfileExists);
        ImportProfile = new RelayCommand(() => Profile(ImportProfileNow));
        ExportProfile = new RelayCommand(() => Profile(ExportProfileNow), () => ProfileExists);
        UseGameProfile = new RelayCommand(() => GameProfileAction(UseGameProfileNow), () => !busy && SelectedGameProfile is { } p && !p.Active);
        NewGameProfile = new RelayCommand(() => GameProfileAction(NewGameProfileNow), () => !busy && Check.LooksLikeGame);
        RenameGameProfile = new RelayCommand(() => GameProfileAction(RenameGameProfileNow), () => SelectedGameProfile is not null);
        DeleteGameProfile = new RelayCommand(() => GameProfileAction(DeleteGameProfileNow), () => !busy && SelectedGameProfile is { } p && !p.Active);
        UndoSaveChange = new RelayCommand(() => GameProfileAction(UndoSaveChangeNow), () => !busy && Check.LooksLikeGame && GameProfiles.LastChange is not null);
        OpenGameProfiles = new RelayCommand(() => GameProfileAction(() =>
        {
            Directory.CreateDirectory(GameProfiles.Root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(GameProfiles.Root) { UseShellExecute = true })?.Dispose();
        }));

        ProfileNames = new(SettingsProfiles.Names());
        LoadDirectStart();
        ShowGameProfiles(null);
        ShowSeats();
        Recheck();
    }

    public void Attach(ILauncherView launcherView) => view = launcherView;
    public LauncherSettings Settings => s;

    public string Title => $"{LauncherState.Title} {DiRT1VR.Updates.CurrentVersion}";
    public string Kicker => LauncherState.Kicker;
    public string Status { get => status; set => Set(ref status, value); }
    public bool Busy { get => busy; private set { if (Set(ref busy, value)) { CommandManager.InvalidateRequerySuggested(); Raise(nameof(CanTickDirectStart)); } } }

    // ---- Pages and view

    public bool SimpleView
    {
        get => s.SimpleView;
        set { if (Set(s.SimpleView, value, v => s.SimpleView = v)) { Raise(nameof(FullView)); Save(); } }
    }
    public bool FullView => !SimpleView;
    public int Page
    {
        get => Math.Clamp(s.LauncherPage, 0, 4);
        set => Set(s.LauncherPage, value, v => s.LauncherPage = v);
    }
    public bool IsCollapsed(string section) => s.CollapsedSections.Contains(section);
    public void SetCollapsed(string section, bool collapsed)
    {
        s.CollapsedSections.RemoveAll(title => title == section);
        if (collapsed) s.CollapsedSections.Add(section);
        Save();
    }
    public int LookIndex
    {
        get => string.Equals(s.LauncherUi, "classic", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        set { if (Set(LookIndex, value, v => s.LauncherUi = v == 1 ? "classic" : "modern")) Save(); }
    }

    // ---- Game

    public List<string> GameFolders { get; }
    private string gameFolder;
    public string GameFolder
    {
        get => gameFolder;
        set { if (Set(ref gameFolder, value ?? "")) { s.GameFolder = gameFolder.Trim(); Recheck(); LoadDirectStart(); ShowGameProfiles(null); } }
    }
    public GameCheck Check { get; private set; } = new(false, false, "", false);
    public string BuildText => Check.BuildText;
    public bool RestorePending => Check.Pending;

    private void Recheck()
    {
        Check = LauncherState.Check(GameFolder);
        if (Check.Pending) Status = GameCheck.PendingText;
        Raise(nameof(Check), nameof(BuildText), nameof(RestorePending), nameof(CanTickDirectStart), nameof(DirectStartNote), nameof(ScanOffered));
        ShowTelemetry();
        CommandManager.InvalidateRequerySuggested();
    }

    // ---- VR runtime

    public List<Choice> RuntimeChoices { get; }
    public string Runtime
    {
        get => s.Runtime;
        set { if (Set(s.Runtime, value, v => s.Runtime = v)) Raise(nameof(RuntimeSummary), nameof(RuntimeIsOther)); }
    }
    public bool RuntimeIsOther => Runtime == OpenXrRuntimes.Other;
    public string RuntimeSummary => OpenXrRuntimes.Describe(Runtime);
    public ObservableCollection<LayerItem> Layers { get; }
    public bool HasLayers => Layers.Count > 0;
    public string LayersText => LauncherState.LayersText(Layers.Count);

    private void ChooseRuntimeManifest()
    {
        var current = OpenXrRuntimes.OtherManifest;
        if (view.OpenFile("OpenXR runtime manifest (*.json)|*.json", "Choose the OpenXR runtime's 32-bit manifest (.json)",
                current is not null && File.Exists(current) ? Path.GetDirectoryName(current) : null) is not { } file) return;
        OpenXrRuntimes.OtherManifest = s.OtherRuntimeManifest = file;
        Raise(nameof(RuntimeSummary));
    }

    // ---- VR view

    public int EyePercent { get => s.EyePercent; set => Set(s.EyePercent, value, v => s.EyePercent = v); }
    public int NearCm { get => Math.Clamp(s.NearCm, 2, 10); set => Set(s.NearCm, value, v => s.NearCm = v); }
    public int FovPercent { get => Math.Clamp(s.FovPercent, 70, 100); set => Set(s.FovPercent, value, v => s.FovPercent = v); }
    public string EyeSizeNote { get; } = LauncherState.EyeSizeNote();
    public bool HasEyeSizeNote => EyeSizeNote.Length > 0;
    public int MsaaIndex
    {
        get => s.Msaa switch { < 0 => 0, 0 or 1 => 1, 2 => 2, _ => 3 };
        set => Set(MsaaIndex, value, v => s.Msaa = v switch { 0 => -1, 1 => 0, 2 => 2, _ => 4 });
    }
    public int MirrorIndex { get => Math.Clamp(s.Mirror, 0, 2); set => Set(s.Mirror, Math.Max(0, value), v => s.Mirror = v); }
    public bool CockpitStart { get => s.CockpitStart; set => Set(s.CockpitStart, value, v => s.CockpitStart = v); }
    public int StartViewIndex
    {
        get => s.StartView == "dashboard" ? 0 : 1;
        set => Set(StartViewIndex, value, v => s.StartView = v == 0 ? "dashboard" : "head-cam");
    }
    public bool HideDriver { get => s.HideDriver; set => Set(s.HideDriver, value, v => s.HideDriver = v); }
    public bool HideCodriver { get => s.HideCodriver; set => Set(s.HideCodriver, value, v => s.HideCodriver = v); }
    public bool SharpVr { get => s.SharpVr; set => Set(s.SharpVr, value, v => s.SharpVr = v); }
    public bool NoBloomVr { get => s.NoBloomVr; set => Set(s.NoBloomVr, value, v => s.NoBloomVr = v); }
    public bool SteadyCockpit { get => s.SteadyCockpit; set => Set(s.SteadyCockpit, value, v => s.SteadyCockpit = v); }
    public bool StereoOutside { get => s.StereoOutside; set => Set(s.StereoOutside, value, v => s.StereoOutside = v); }
    public bool BackgroundPlay { get => s.BackgroundPlay; set => Set(s.BackgroundPlay, value, v => s.BackgroundPlay = v); }
    // ---- Monitor video (MonitorVideo.cs)

    private static readonly List<(MonitorVideo.Mode Size, List<int> Rates)> monitorModes = MonitorVideo.Modes();
    public List<Choice> MonitorResolutionChoices { get; } =
        [new("", "The game's setting"), .. monitorModes.Select(m => new Choice(m.Size.Id, $"{m.Size.Width} x {m.Size.Height}"))];
    public string MonitorResolution
    {
        get => MonitorResolutionChoices.Any(c => c.Id == s.MonitorResolution) ? s.MonitorResolution : "";
        set { if (Set(s.MonitorResolution, value ?? "", v => s.MonitorResolution = v)) Raise(nameof(MonitorRefreshChoices), nameof(MonitorRefresh)); }
    }
    public List<Choice> MonitorRefreshChoices =>
        [new("0", "The game's setting"), .. (monitorModes.FirstOrDefault(m => m.Size.Id == s.MonitorResolution).Rates
            ?? monitorModes.SelectMany(m => m.Rates).Distinct().OrderDescending().ToList()).Select(r => new Choice(r.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{r} Hz"))];
    public string MonitorRefresh
    {
        get => MonitorRefreshChoices.Any(c => c.Id == s.MonitorRefresh.ToString(System.Globalization.CultureInfo.InvariantCulture))
            ? s.MonitorRefresh.ToString(System.Globalization.CultureInfo.InvariantCulture) : "0";
        set => Set(MonitorRefresh, value ?? "0", v => s.MonitorRefresh = int.TryParse(v, out var hz) ? hz : 0);
    }
    public List<Choice> MonitorDisplayChoices { get; } = MonitorVideo.Displays.Select(d => new Choice(d.Id, d.Label)).ToList();
    public string MonitorDisplay { get => s.MonitorDisplay ?? ""; set => Set(s.MonitorDisplay, value ?? "", v => s.MonitorDisplay = v); }
    public List<Choice> MonitorVsyncChoices { get; } = MonitorVideo.Vsyncs.Select(d => new Choice(d.Id, d.Label)).ToList();
    public string MonitorVsync { get => s.MonitorVsync ?? ""; set => Set(s.MonitorVsync, value ?? "", v => s.MonitorVsync = v); }
    public List<Choice> MonitorMsaaChoices { get; } =
        MonitorVideo.MsaaLevels.Select(m => new Choice(m.Level.ToString(System.Globalization.CultureInfo.InvariantCulture), m.Label)).ToList();
    public string MonitorMsaa
    {
        get => (s.MonitorMsaa is 0 or 2 or 4 ? s.MonitorMsaa : -1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        set => Set(MonitorMsaa, value ?? "-1", v => s.MonitorMsaa = int.TryParse(v, out var level) ? level : -1);
    }
    public List<Choice> MonitorQualityChoices { get; } = MonitorVideo.Qualities.Select(d => new Choice(d.Id, d.Label)).ToList();
    public string MonitorQuality { get => s.MonitorQuality ?? ""; set => Set(s.MonitorQuality, value ?? "", v => s.MonitorQuality = v); }

    public bool PhotoMode { get => s.PhotoMode; set => Set(s.PhotoMode, value, v => s.PhotoMode = v); }
    public bool PhotoJpeg { get => s.PhotoJpeg; set => Set(s.PhotoJpeg, value, v => s.PhotoJpeg = v); }
    public bool PhotoCross { get => s.PhotoCross; set => Set(s.PhotoCross, value, v => s.PhotoCross = v); }
    public string PhotoHelp => LauncherState.PhotoHelp;
    public ICommand OpenPhotos { get; }
    public ICommand BrowseNeural { get; }
    public string? NeuralRuntimeFolder
    {
        get => s.NeuralRuntimeFolder;
        set => Set(s.NeuralRuntimeFolder, value, v => { s.NeuralRuntimeFolder = string.IsNullOrWhiteSpace(v) ? null : v; Raise(nameof(NeuralNote), nameof(NeuralReady)); });
    }
    public string NeuralNote => NeuralRendering.Describe(s.NeuralRuntimeFolder);
    public bool NeuralReady => NeuralRendering.Valid(s.NeuralRuntimeFolder);
    public bool NeuralWhileDriving { get => s.NeuralWhileDriving; set => Set(s.NeuralWhileDriving, value, v => s.NeuralWhileDriving = v); }
    public string[] NeuralStyles => NeuralRendering.Styles;
    public int NeuralStyleIndex { get => NeuralRendering.StyleIndex(s.NeuralStyle); set => Set(NeuralRendering.StyleIndex(s.NeuralStyle), value, v => s.NeuralStyle = NeuralRendering.StyleValue(v)); }
    public int NeuralStrength { get => s.NeuralStrength; set => Set(s.NeuralStrength, value, v => s.NeuralStrength = v); }
    public int NeuralTone { get => s.NeuralTone; set => Set(s.NeuralTone, value, v => s.NeuralTone = v); }
    public int NeuralDetail { get => s.NeuralDetail; set => Set(s.NeuralDetail, value, v => s.NeuralDetail = v); }
    public int NeuralPasses { get => s.NeuralPasses; set => Set(s.NeuralPasses, value, v => s.NeuralPasses = v); }
    public int NeuralMix { get => s.NeuralMix; set => Set(s.NeuralMix, value, v => s.NeuralMix = v); }
    public int NeuralResolution { get => s.NeuralResolution; set => Set(s.NeuralResolution, value, v => s.NeuralResolution = v); }
    public int NeuralFoveation { get => s.NeuralFoveation; set => Set(s.NeuralFoveation, value, v => s.NeuralFoveation = v); }
    public bool SkipIntro { get => s.SkipIntro; set => Set(s.SkipIntro, value, v => s.SkipIntro = v); }
    public bool DetailAllAround { get => s.DetailAllAround; set => Set(s.DetailAllAround, value, v => s.DetailAllAround = v); }
    public bool LargeAddressAware { get => s.LargeAddressAware; set => Set(s.LargeAddressAware, value, v => s.LargeAddressAware = v); }
    public bool FpsDisplay { get => s.FpsDisplay; set => Set(s.FpsDisplay, value, v => s.FpsDisplay = v); }
    public bool FpsFixed { get => s.FpsFixed; set => Set(s.FpsFixed, value, v => s.FpsFixed = v); }
    public bool HudFollow { get => s.HudFollow; set => Set(s.HudFollow, value, v => s.HudFollow = v); }
    // The race HUD's parts, each ticked when shown.
    public List<HudPart> HudParts { get; }

    // ---- Race HUD and menu screen

    public int HudDistance { get => s.HudDistanceCm; set => Set(s.HudDistanceCm, value, v => s.HudDistanceCm = v); }
    public int HudWidth { get => s.HudWidthCm; set => Set(s.HudWidthCm, value, v => s.HudWidthCm = v); }
    public int HudHeight { get => s.HudHeightCm; set => Set(s.HudHeightCm, value, v => s.HudHeightCm = v); }
    public int ScreenDistance { get => s.ScreenDistanceCm; set => Set(s.ScreenDistanceCm, value, v => s.ScreenDistanceCm = v); }
    public int ScreenWidth { get => s.ScreenWidthCm; set => Set(s.ScreenWidthCm, value, v => s.ScreenWidthCm = v); }
    public int ScreenHeight { get => s.ScreenHeightCm; set => Set(s.ScreenHeightCm, value, v => s.ScreenHeightCm = v); }
    public int ScreenCurve { get => s.ScreenCurvePercent; set => Set(s.ScreenCurvePercent, value, v => s.ScreenCurvePercent = v); }
    public bool ScreenFollow { get => s.ScreenFollow; set => Set(s.ScreenFollow, value, v => s.ScreenFollow = v); }

    // ---- Seat positions

    public ObservableCollection<object> Seats { get; } = [];
    public bool SeatsListed => Seats.FirstOrDefault() is SeatPosition;
    public List<SeatPosition> SelectedSeats { get; set; } = [];

    private void ShowSeats()
    {
        Seats.Clear();
        var (list, error) = LauncherState.Seats();
        foreach (var seat in list) Seats.Add(seat);
        if (error is not null) Status = error;
        if (Seats.Count == 0) Seats.Add(LauncherState.NoSeats);
        SelectedSeats = [];
        Raise(nameof(SeatsListed));
    }

    private void ResetSeats(List<string> cars)
    {
        if (cars.Count == 0) return;
        Status = LauncherState.ResetSeats(cars);
        ShowSeats();
    }

    // ---- Controls

    public string DrivingSummary => LauncherState.DrivingSummary();
    public int RumblePercent { get => Math.Clamp(s.RumblePercent, 100, 400); set => Set(s.RumblePercent, value, v => s.RumblePercent = v); }
    public int RumbleEngine { get => Math.Clamp(s.RumbleEngine, 0, 100); set => Set(s.RumbleEngine, value, v => s.RumbleEngine = v); }
    public int FfbWeight { get => Math.Clamp(s.FfbWeight, 0, 200); set => Set(s.FfbWeight, value, v => s.FfbWeight = v); }
    public int FfbEffects { get => Math.Clamp(s.FfbEffects, 0, 200); set => Set(s.FfbEffects, value, v => s.FfbEffects = v); }
    public int RumbleBraking { get => Math.Clamp(s.RumbleBraking, 0, 100); set => Set(s.RumbleBraking, value, v => s.RumbleBraking = v); }
    public bool LevelHorizon { get => s.LevelHorizon; set => Set(s.LevelHorizon, value, v => s.LevelHorizon = v); }
    public Shortcut RecenterKey { get => new(s.RecenterKey, s.RecenterMods); set { (s.RecenterKey, s.RecenterMods) = (value.Key, value.Mods); RaiseKeys(); } }
    public Shortcut PanelKey { get => new(s.PanelKey, 0); set { s.PanelKey = value.Key; RaiseKeys(); } }
    public Shortcut VrKey { get => new(s.VrKey, s.VrMods); set { (s.VrKey, s.VrMods) = (value.Key, value.Mods); RaiseKeys(); } }
    public Shortcut FpsKey { get => new(s.FpsKey, s.FpsMods); set { (s.FpsKey, s.FpsMods) = (value.Key, value.Mods); RaiseKeys(); } }
    public Shortcut ShotKey { get => new(s.ShotKey, s.ShotMods); set { (s.ShotKey, s.ShotMods) = (value.Key, value.Mods); RaiseKeys(); } }
    private string? capturing;
    public string VrButtonText => capturingVr ?? LauncherState.VrDevice(s)?.ToString() ?? "(none)";
    private string? capturingVr;
    public ICommand SetVrButton { get; }
    public ICommand ClearVrButton { get; }
    public ICommand StopVr { get; }
    public ICommand ToggleVr { get; }

    private async Task CaptureVrButton()
    {
        capturingVr = "Press the button on your controller or wheel (10 s)…";
        RaiseKeys();
        try
        {
            var found = await Joysticks.Capture(TimeSpan.FromSeconds(10), CancellationToken.None);
            if (found is not null) (s.VrDevice, s.VrButton) = (found.Device, found.Button);
            else Status = "No button was pressed (or no controller or wheel is connected).";
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { Status = error.Message; }
        finally
        {
            capturingVr = null;
            RaiseKeys();
        }
    }

    public string RecenterButtonText => capturing ?? LauncherState.RecenterDevice(s)?.ToString() ?? "(none)";
    public string KeyHelp => LauncherState.KeyHelp(PanelKey, RecenterKey, LauncherState.RecenterDevice(s), FpsKey, ShotKey, VrKey, s.PanelPadButton);
    public string PanelPadHelp => LauncherState.PanelPadHelp;
    public string[] PanelPadButtons { get; } = LauncherState.PanelPadButtons.Select(b => b.Name).ToArray();
    public int PanelPadIndex
    {
        get => LauncherState.PanelPadIndex(s.PanelPadButton);
        set { s.PanelPadButton = LauncherState.PanelPadButtons[Math.Clamp(value, 0, LauncherState.PanelPadButtons.Length - 1)].Mask; RaiseKeys(); }
    }

    private void RaiseKeys()
    {
        Raise(nameof(RecenterKey), nameof(PanelKey), nameof(VrKey), nameof(FpsKey), nameof(ShotKey), nameof(RecenterButtonText), nameof(VrButtonText), nameof(KeyHelp));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task CaptureRecenterButton()
    {
        capturing = "Press the button on your controller or wheel (10 s)…";
        RaiseKeys();
        try
        {
            var found = await Joysticks.Capture(TimeSpan.FromSeconds(10), CancellationToken.None);
            if (found is not null) (s.RecenterDevice, s.RecenterButton) = (found.Device, found.Button);
            else Status = "No button was pressed (or no controller or wheel is connected).";
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { Status = error.Message; }
        finally
        {
            capturing = null;
            RaiseKeys();
        }
    }

    // ---- Telemetry (the game's own settings file)

    public bool TelemetryReadable => telemetryRead is not null;
    private bool telemetryOn;
    private string telemetryIp = "", telemetryPort = "";
    private int telemetryDetail;
    public bool TelemetryOn
    {
        get => telemetryOn;
        set { if (Set(ref telemetryOn, value) && value && TelemetryDetail == 0) TelemetryDetail = 3; }
    }
    public string TelemetryIp { get => telemetryIp; set => Set(ref telemetryIp, value); }
    public string TelemetryPort { get => telemetryPort; set => Set(ref telemetryPort, value); }
    public int TelemetryDetail { get => telemetryDetail; set => Set(ref telemetryDetail, value); }
    public string TelemetryNote => LauncherState.TelemetryNote(TelemetryReadable);

    private void ShowTelemetry()
    {
        telemetryRead = LauncherState.ReadTelemetry(GameFolder);
        var t = telemetryRead ?? LauncherState.TelemetryDefaults;
        telemetryOn = t.Enabled;
        telemetryIp = t.Ip;
        telemetryPort = Math.Clamp(t.Port, 1, 65535).ToString(System.Globalization.CultureInfo.InvariantCulture);
        telemetryDetail = Math.Clamp(t.ExtraData, 0, 3);
        Raise(nameof(TelemetryOn), nameof(TelemetryIp), nameof(TelemetryPort), nameof(TelemetryDetail), nameof(TelemetryReadable), nameof(TelemetryNote));
    }

    // ---- Direct start

    public bool DirectStartAvailable => rallyWorld.Count > 0;
    public bool CanTickDirectStart => !busy && Check.LooksLikeGame && (DirectStartAvailable || !lists.FromSave);
    public string DirectStartHelp => LauncherState.DirectStartHelp;
    // The scan in DiRT is only the fallback, for when the save cannot be read directly.
    public bool ScanOffered => Check.LooksLikeGame && !lists.FromSave;
    public string ScanButton => LauncherState.ScanButton;
    // Ticked with no lists (the save could not be read): the events are read in DiRT first, then it stays ticked.
    public bool DirectStart
    {
        get => s.DirectStart && DirectStartAvailable;
        set
        {
            if (!value || DirectStartAvailable) { Set(s.DirectStart, value, v => s.DirectStart = v); return; }
            Raise(nameof(DirectStart));
            if (Scan.CanExecute(null)) Scan.Execute(null);
        }
    }
    private string? scanNote;
    public string DirectStartNote => scanNote ?? lists.Note;
    public int Laps { get => Math.Clamp(s.DirectStartLaps, 1, 5); set => Set(s.DirectStartLaps, Math.Clamp(value, 1, 5), v => s.DirectStartLaps = v); }
    public int[] LapChoices { get; } = [1, 2, 3, 4, 5];
    public List<Choice> DifficultyChoices { get; } = LauncherSettings.Difficulties.Select(d => new Choice(d.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), d.Label)).ToList();
    public Choice Difficulty
    {
        get => DifficultyChoices.FirstOrDefault(c => c.Id == s.DirectStartDifficulty.ToString(System.Globalization.CultureInfo.InvariantCulture)) ?? DifficultyChoices[0];
        set => Set(s.DirectStartDifficulty, int.TryParse(value?.Id, out var n) ? n : 0, v => s.DirectStartDifficulty = v);
    }
    public List<Choice> GearboxChoices { get; } = LauncherSettings.Gearboxes.Select(g => new Choice(g.Value, g.Label)).ToList();
    public Choice Gearbox
    {
        get => GearboxChoices.FirstOrDefault(c => c.Id == s.Gearbox) ?? GearboxChoices[0];
        set => Set(s.Gearbox, value?.Id ?? "", v => s.Gearbox = v);
    }
    public List<Choice> DirectStartModeChoices { get; } = LauncherSettings.DirectStartModes.Select(m => new Choice(m.Value, m.Label)).ToList();
    public Choice DirectStartMode
    {
        get => DirectStartModeChoices.FirstOrDefault(c => c.Id == s.DirectStartModeId) ?? DirectStartModeChoices[0];
        set
        {
            if ((value?.Id ?? "race") == s.DirectStartModeId) return;
            s.DirectStartMode = value?.Id ?? "race";
            LoadDirectStart(); // the time trial has its own events
            Raise(nameof(DirectStartMode), nameof(DirectStartIsRace));
        }
    }
    public bool DirectStartIsRace => s.DirectStartModeId == "race";
    public List<Choice> Disciplines { get; private set; } = [];
    public List<Choice> Countries { get; private set; } = [];
    public List<Choice> Tracks { get; private set; } = [];
    public List<Choice> Classes { get; private set; } = [];
    public List<Choice> Cars { get; private set; } = [];
    private Choice? discipline, country, track, carClass, car;
    public Choice? Discipline { get => discipline; set { if (Set(ref discipline, value)) FollowDirectStart(0, null); } }
    public Choice? Country { get => country; set { if (Set(ref country, value)) FollowDirectStart(1, null); } }
    public Choice? Track { get => track; set { if (Set(ref track, value)) StoreDirectStart(); } }
    public Choice? CarClass { get => carClass; set { if (Set(ref carClass, value)) FollowDirectStart(3, null); } }
    public Choice? Car { get => car; set { if (Set(ref car, value)) StoreDirectStart(); } }

    private List<Choice> Choices(IEnumerable<string> ids)
    {
        var texts = GameText.For(GameFolder);
        return ids.Select(id => new Choice(id, RallyWorld.Name(id, texts))).ToList();
    }
    private static Choice? Pick(List<Choice> list, string? id) => list.FirstOrDefault(c => c.Id == id) ?? list.FirstOrDefault();

    private void LoadDirectStart()
    {
        lists = RallyWorld.Read(GameFolder, s.TimeTrial);
        rallyWorld = lists.Disciplines;
        var saved = s.DirectStartChoice.Split('|');
        var picks = saved.Length == 5 ? saved : null;
        fillingDirectStart = true;
        Disciplines = Choices(rallyWorld.Select(d => d.Id));
        discipline = Pick(Disciplines, picks?[0]);
        fillingDirectStart = false;
        FollowDirectStart(0, picks);
        Raise(nameof(Disciplines), nameof(Discipline), nameof(DirectStartAvailable), nameof(DirectStart), nameof(DirectStartNote), nameof(Laps),
            nameof(CanTickDirectStart), nameof(ScanOffered));
    }

    // The lists after the one that changed follow it (keeping the saved picks when they are there).
    private void FollowDirectStart(int changed, string[]? saved)
    {
        if (fillingDirectStart) return;
        fillingDirectStart = true;
        var d = rallyWorld.FirstOrDefault(x => x.Id == discipline?.Id);
        if (changed == 0)
        {
            Countries = Choices(d?.Countries.Select(c => c.Id) ?? []);
            country = Pick(Countries, saved?[1]);
            Classes = Choices(d?.Classes.Select(c => c.Id) ?? []);
            carClass = Pick(Classes, saved?[3]);
        }
        if (changed <= 1)
        {
            Tracks = Choices(d?.Countries.FirstOrDefault(c => c.Id == country?.Id)?.Tracks ?? []);
            track = Pick(Tracks, saved?[2]);
        }
        if (changed is 0 or 3)
        {
            Cars = Choices(d?.Classes.FirstOrDefault(c => c.Id == carClass?.Id)?.Cars ?? []);
            car = Pick(Cars, saved?[4]);
        }
        fillingDirectStart = false;
        Raise(nameof(Countries), nameof(Country), nameof(Classes), nameof(CarClass), nameof(Tracks), nameof(Track), nameof(Cars), nameof(Car));
        StoreDirectStart();
    }

    private void StoreDirectStart()
    {
        if (fillingDirectStart) return;
        var picks = new[] { discipline, country, track, carClass, car }.Select(c => c?.Id ?? "").ToArray();
        if (picks.All(p => p.Length > 0)) s.DirectStartChoice = RallyWorld.Event(picks[0], picks[1], picks[2], picks[3], picks[4]);
    }

    // ---- Game profiles (DiRT's careers)

    public ObservableCollection<GameProfileItem> GameProfileList { get; } = [];
    private GameProfileItem? selectedGameProfile;
    public GameProfileItem? SelectedGameProfile { get => selectedGameProfile; set { if (Set(ref selectedGameProfile, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string LiveSaveLine { get; private set; } = "";
    public string GameProfilesHelp => LauncherState.GameProfilesHelp;
    public string UndoNote => GameProfiles.LastChange is { } last ? $"Undo puts back DiRT's save from before: {last.What} ({last.When:g})." : "";
    public bool HasGameProfiles => GameProfileList.Count > 0;
    public ICommand UseGameProfile { get; }
    public ICommand NewGameProfile { get; }
    public ICommand RenameGameProfile { get; }
    public ICommand DeleteGameProfile { get; }
    public ICommand UndoSaveChange { get; }
    public ICommand OpenGameProfiles { get; }

    private void ShowGameProfiles(string? select)
    {
        var active = GameProfiles.ActiveId;
        select ??= selectedGameProfile?.Profile.Id;
        GameProfileList.Clear();
        foreach (var profile in GameProfiles.List()) GameProfileList.Add(new(profile, profile.Id == active));
        SelectedGameProfile = GameProfileList.FirstOrDefault(p => p.Profile.Id == select) ?? GameProfileList.FirstOrDefault(p => p.Active) ?? GameProfileList.FirstOrDefault();
        LiveSaveLine = LauncherState.LiveSaveLine(GameFolder);
        Raise(nameof(LiveSaveLine), nameof(UndoNote), nameof(HasGameProfiles));
        CommandManager.InvalidateRequerySuggested();
    }

    // Every profile action: its outcome in the status line, the lists (and Direct start's events) shown again.
    private void GameProfileAction(Func<string?> action)
    {
        try { if (action() is { } done) Status = done; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            Status = error.Message;
        }
        ShowGameProfiles(null);
        LoadDirectStart();
    }
    private void GameProfileAction(Action action) => GameProfileAction(() => { action(); return null; });

    private string? UseGameProfileNow()
    {
        if (SelectedGameProfile is not { } item) return null;
        if (!view.Confirm($"Put \"{item.Profile.Name}\" into DiRT?\n\nThe save DiRT has now goes back into its own profile (or is kept as a new one), and a backup is made first: Undo puts it back."))
            return null;
        return GameProfiles.Use(GameFolder, item.Profile);
    }

    private string? NewGameProfileNow()
    {
        var live = GameProfiles.Live(GameFolder, out _);
        if (view.AskNewGameProfile(live is null ? "New career" : $"{(live.Player.Length > 0 ? live.Player : "My save")} - everything unlocked", live is not null) is not { } answer)
            return null;
        var made = GameProfiles.Create(GameFolder, answer.Name, answer.Start);
        ShowGameProfiles(made.Id);
        return $"Made \"{made.Name}\". Use puts it into DiRT.";
    }

    private string? RenameGameProfileNow()
    {
        if (SelectedGameProfile is not { } item || view.AskText("New name for this profile:", item.Profile.Name) is not { } name) return null;
        GameProfiles.Rename(item.Profile, name);
        return $"Renamed to \"{name.Trim()}\".";
    }

    private string? DeleteGameProfileNow()
    {
        if (SelectedGameProfile is not { } item) return null;
        if (!view.Confirm($"Move \"{item.Profile.Name}\" to the Recycle Bin?\n\nDiRT's own save is not touched. The Recycle Bin can restore it."))
            return null;
        GameProfiles.Delete(item.Profile);
        return $"\"{item.Profile.Name}\" is in the Recycle Bin.";
    }

    private string? UndoSaveChangeNow()
    {
        if (GameProfiles.LastChange is not { } last) return null;
        if (!view.Confirm($"Undo \"{last.What}\" ({last.When:g})?\n\nDiRT gets back the save it had before; the save it has now is backed up first.")) return null;
        return GameProfiles.Undo(GameFolder);
    }

    // ---- Profiles

    public ObservableCollection<string> ProfileNames { get; }
    private string profileName = "";
    public string ProfileName { get => profileName; set { if (Set(ref profileName, value ?? "")) CommandManager.InvalidateRequerySuggested(); } }
    private bool ProfileExists => ProfileNames.Any(name => string.Equals(name, ProfileName.Trim(), StringComparison.OrdinalIgnoreCase));
    public string ProfileNote => LauncherState.ProfileNote;

    private void Profile(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { Status = error.Message; }
    }

    private void ShowProfiles(string? select)
    {
        ProfileNames.Clear();
        foreach (var name in SettingsProfiles.Names()) ProfileNames.Add(name);
        ProfileName = select ?? "";
    }

    private void SaveProfileNow()
    {
        var name = ProfileName.Trim();
        SettingsProfiles.Save(name, s);
        ShowProfiles(name);
        Status = $"The VR settings are saved as profile \"{name}\".";
    }

    private void LoadProfileNow()
    {
        var name = ProfileName.Trim();
        s.CopyVrSettings(SettingsProfiles.Load(name));
        RaiseSettings();
        Save();
        Status = $"Profile \"{name}\" loaded.";
    }

    private void DeleteProfileNow()
    {
        var name = ProfileName.Trim();
        if (!view.Confirm($"Delete the profile \"{name}\"?")) return;
        SettingsProfiles.Delete(name);
        ShowProfiles(null);
        Status = $"Profile \"{name}\" deleted.";
    }

    private void ImportProfileNow()
    {
        if (view.OpenFile("DiRT 1 VR profile (*.json)|*.json", "Import a settings profile", null) is not { } file) return;
        var name = SettingsProfiles.Import(file);
        ShowProfiles(name);
        Status = $"Profile \"{name}\" imported: Load uses it.";
    }

    private void ExportProfileNow()
    {
        var name = ProfileName.Trim();
        if (view.SaveFile("DiRT 1 VR profile (*.json)|*.json", name + ".json", "Export a settings profile") is not { } file) return;
        SettingsProfiles.Export(name, file);
        Status = $"Profile \"{name}\" exported to {file}.";
    }

    // ---- Logs and updates

    public bool Diagnostics { get => s.Diagnostics; set => Set(s.Diagnostics, value, v => s.Diagnostics = v); }
    public string LogsNote => LauncherState.LogsNote;
    public UpdatesViewModel Updates { get; }

    // ---- Commands

    public ICommand LaunchVr { get; }

    // ---- VR graphics quality (GraphicsQuality): a preset, Recommend for this PC, Undo, the last VR session

    private (string Preset, int Eye)? qualityUndo;
    private string qualityStatus = "";
    private LastVrSession? LastSession { get; set; } = LastVrSession.Load();
    public ICommand Recommend { get; }
    public ICommand UndoQuality { get; }
    public bool CanUndoQuality => qualityUndo is not null;
    public IReadOnlyList<string> QualityChoices { get; } = ["The game's own settings", .. GraphicsQuality.Presets.Select(p => p.Label)];
    public int QualityIndex
    {
        get => GraphicsQuality.Find(s.VrQuality) is { } p ? GraphicsQuality.Rank(p.Id) + 1 : 0;
        set
        {
            if (value == QualityIndex || value < 0) return;
            qualityUndo = (s.VrQuality, s.EyePercent);
            s.VrQuality = value == 0 ? "" : GraphicsQuality.Presets[value - 1].Id;
            QualityStatus = "";
            Raise(nameof(QualityIndex), nameof(QualityNote), nameof(CanUndoQuality));
        }
    }
    public string QualityNote => GraphicsQuality.Find(s.VrQuality) is { } p
        ? GraphicsQuality.Describe(p) + " Written into DiRT's settings for VR sessions only; put back after play."
        : "DiRT's own graphics settings (its Options menu) in VR too.";
    public string QualityStatus { get => qualityStatus; private set => Set(ref qualityStatus, value); }
    public string LastSessionText => LastSession?.Describe() ?? "No measured VR session yet.";

    private void RecommendNow()
    {
        LastSession = LastVrSession.Load();
        Raise(nameof(LastSessionText));
        var advice = Recommendation.For(LastSession, s);
        if (advice.Changes)
        {
            qualityUndo = (s.VrQuality, s.EyePercent);
            s.VrQuality = advice.Preset;
            s.EyePercent = advice.EyePercent;
            Raise(nameof(QualityIndex), nameof(QualityNote), nameof(EyePercent), nameof(CanUndoQuality));
        }
        QualityStatus = advice.Reason + (advice.Changes ? " (Undo puts the settings back.)" : "");
    }
    public ICommand LaunchFlat { get; }
    public ICommand Scan { get; }
    public ICommand Restore { get; }
    public ICommand Defaults { get; }
    public ICommand Browse { get; }
    public ICommand BrowseRuntime { get; }
    public ICommand ResetSelectedSeats { get; }
    public ICommand ResetAllSeats { get; }
    public ICommand SetUpDriving { get; }
    public ICommand SetRecenterButton { get; }
    public ICommand ClearRecenterButton { get; }
    public ICommand OpenLogs { get; }
    public ICommand CleanUp { get; }
    public ICommand Help { get; }
    public ICommand SaveProfile { get; }
    public ICommand LoadProfile { get; }
    public ICommand DeleteProfile { get; }
    public ICommand ImportProfile { get; }
    public ICommand ExportProfile { get; }

    // Every setting shown again (after defaults, a profile, or the in-game panel's changes).
    private void RaiseSettings()
    {
        Raise(string.Empty);
        foreach (var part in HudParts) part.Refresh();
    }

    private void RestoreDefaults()
    {
        s.RestoreDefaults();
        RaiseSettings();
        Save();
        Status = "The VR settings are back to their defaults.";
    }

    public void Save()
    {
        try { s.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // Reads the events the save has unlocked (DiRT walks its menus and closes), once more if a key
    // was missed; then Direct start is ticked when it worked. Every outcome says so in the section.
    private async Task ReadEvents()
    {
        string? error = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            LauncherState.RemoveScanError();
            scanNote = attempt == 0 ? LauncherState.ScanStarted : LauncherState.ScanRetry;
            Status = scanNote;
            Raise(nameof(DirectStartNote));
            launchError = null;
            await Launch(vr: false, scan: true);
            error = LauncherState.ScanError();
            if (error is null && launchError is null && RallyWorld.Load().Count > 0) break;
            if (error is null) { error = launchError ?? "DiRT closed before they were read"; break; } // only a missed key is worth another go
        }
        scanNote = null;
        LoadDirectStart();
        if (error is null && rallyWorld.Count > 0) s.DirectStart = true;
        Status = LauncherState.ScanFinished(rallyWorld.Count, error);
        if (error is not null) scanNote = Status;
        Raise(nameof(DirectStart), nameof(DirectStartNote));
        Save();
    }

    private string? launchError; // why the last launch did not start, or null

    public bool SessionRunning { get; private set; }
    public event Action? SessionEnded;

    private async Task Launch(bool vr, bool scan = false)
    {
        s.GameFolder = GameFolder.Trim();
        StoreDirectStart();
        try { s.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Status = launchError = error.Message; return; }
        var port = int.TryParse(TelemetryPort, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : 0;
        if (LauncherState.ApplyTelemetry(GameFolder, ref telemetryRead, TelemetryOn, TelemetryIp, port, TelemetryDetail) is { } telemetryProblem)
        {
            Status = launchError = telemetryProblem;
            return;
        }
        if (!scan && DrivingControls.MissingDevicesQuestion(view.Handle) is { } missing && !view.Confirm(missing)) return;
        Busy = SessionRunning = true;
        var progress = new Progress<string>(text => Status = text);
        try
        {
            var request = SessionRequests.From(s, s.GameFolder, vr, s.Runtime, scan ? RallyWorld.PathName : null);
            var result = await GameSession.RunAsync(request, progress);
            if (!scan) Status = SessionRequests.Outcome(result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Status = launchError = error.Message;
        }
        finally
        {
            Busy = false;
            // What the in-game settings panel saved during the session.
            if (s.MergePanel())
            {
                Save();
                RaiseSettings();
            }
            ShowSeats();
            LastSession = LastVrSession.Load();
            Raise(nameof(LastSessionText));
            Recheck();
            // The race may have unlocked more, or DiRT made its first save.
            if (!scan) { LoadDirectStart(); ShowGameProfiles(null); }
            SessionRunning = false;
            SessionEnded?.Invoke();
        }
    }
}

// A game profile in the list.
internal sealed record GameProfileItem(GameProfile Profile, bool Active)
{
    public override string ToString() => LauncherState.ProfileLine(Profile, Active);
}
