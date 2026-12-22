using System.Drawing;
using System.Windows.Forms;
namespace DiRT1VR;

// The launcher window: the game folder, VR settings, Launch VR / Launch, and Restore original files.
internal sealed class MainForm : Form
{
    private readonly LauncherSettings settings = LauncherSettings.Load();
    private readonly ComboBox folder = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly Label build = new() { AutoSize = true, Padding = new Padding(0, 4, 0, 4) };
    private readonly ValueSlider eyePercent = new(50, 150, 5, "%");
    private readonly ValueSlider fovPercent = new(70, 100, 5, "%");
    private readonly ValueSlider nearCm = new(2, 10, 1, " cm");
    private readonly ValueSlider rumblePercent = new(100, 400, 25, "%");
    private readonly ValueSlider ffbWeight = new(0, 200, 10, "%");
    private readonly ValueSlider ffbEffects = new(0, 200, 10, "%");
    private readonly ValueSlider rumbleEngine = new(0, 100, 5, "%");
    private readonly ValueSlider rumbleBraking = new(0, 100, 5, "%");
    private readonly ComboBox msaa = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Items = { "The game's setting", "Off", "2x", "4x" } };
    private readonly Label eyeSize = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private readonly ComboBox vrQuality = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, AccessibleName = "VR quality" };
    private readonly Label qualityNote = new() { AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = SystemColors.GrayText };
    private readonly Label qualityStatus = new() { AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = SystemColors.GrayText };
    private readonly Label lastSession = new() { AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = SystemColors.GrayText };
    private readonly Button undoQuality = new() { Text = "Undo", AutoSize = true, Enabled = false };
    private (string Preset, int Eye)? qualityUndo;
    private bool fillingQuality;
    private readonly ValueSlider screenDistance = new(50, 1000, 10, "cm");
    private readonly ValueSlider screenWidth = new(50, 1000, 10, "cm");
    private readonly ValueSlider screenHeight = new(-200, 200, 5, "cm");
    private readonly ValueSlider screenCurve = new(0, 100, 10, "%");
    private readonly CheckBox screenFollow = new() { Text = "The screen turns after you when you look away from it", AutoSize = true };
    private readonly ValueSlider hudDistance = new(30, 1000, 10, "cm");
    private readonly ValueSlider hudWidth = new(10, 1000, 10, "cm");
    private readonly ValueSlider hudHeight = new(-100, 100, 1, "cm");
    private readonly CheckBox skipIntro = new() { Text = "Skip the intro movie", AutoSize = true };
    private readonly CheckBox backgroundPlay = new() { Text = "Keep running behind other windows", AutoSize = true };
    private sealed record Pick(string Id, string Label) { public override string ToString() => Label; }
    private readonly List<(MonitorVideo.Mode Size, List<int> Rates)> monitorModes = MonitorVideo.Modes();
    private readonly ComboBox monitorResolution = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, AccessibleName = "Monitor resolution" };
    private readonly ComboBox monitorRefresh = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, AccessibleName = "Monitor refresh rate" };
    private readonly ComboBox monitorDisplay = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, AccessibleName = "Monitor display" };
    private readonly ComboBox monitorVsync = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, AccessibleName = "Monitor vsync" };
    private readonly ComboBox monitorMsaa = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, AccessibleName = "Monitor antialiasing" };
    private readonly ComboBox monitorQuality = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, AccessibleName = "Monitor graphics quality" };
    private readonly CheckBox photoMode = new() { Text = "Photo Mode (P or the right-stick click in a paused race)", AutoSize = true };
    private readonly CheckBox photoJpeg = new() { Text = "Save as JPEG (100 % quality, about half the size of a PNG)", AutoSize = true };
    private readonly CheckBox photoCross = new() { Text = "Save VR photos cross-eyed (right eye on the left)", AutoSize = true };
    private readonly Button openPhotos = new() { Text = "Open photos folder", AutoSize = true };
    private readonly TextBox neuralFolder = new() { Dock = DockStyle.Fill };
    private readonly Label neuralNote = new() { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0) };
    private readonly CheckBox neuralLive = new() { Text = "Also while driving (heavy on the graphics card, one frame of delay)", AutoSize = true };
    private readonly ComboBox neuralStyle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly ValueSlider neuralStrength = new(0, 200, 10, "%"), neuralTone = new(0, 200, 10, "%"), neuralDetail = new(0, 200, 10, "%"),
        neuralPasses = new(1, 3, 1, ""), neuralMix = new(0, 100, 10, "%"), neuralResolution = new(50, 100, 10, "%"), neuralFoveation = new(0, 80, 10, "%");
    private readonly CheckBox detailAllAround = new() { Text = "Trackside detail all around (where you look, not only ahead)", AutoSize = true };
    private readonly CheckBox largeAddressAware = new() { Text = "Large Address Aware in VR (4 GB; DiRT.exe is put back after play)", AutoSize = true };
    private readonly CheckBox hideDriver = new() { Text = "Hide the driver in VR", AutoSize = true };
    private readonly CheckBox hideCodriver = new() { Text = "Hide the co-driver in VR", AutoSize = true };
    private readonly CheckBox sharpVr = new() { Text = "No depth-of-field or motion blur in VR", AutoSize = true };
    private readonly CheckBox noBloomVr = new() { Text = "No bloom (glow around bright areas) in VR", AutoSize = true };
    private readonly CheckBox steadyCockpit = new() { Text = "Steady cockpit camera (no head bob, lean or shake from the game)", AutoSize = true };
    private readonly CheckBox cockpitStart = new() { Text = "Start races in the cockpit", AutoSize = true };
    private readonly ComboBox panelPad = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox startView = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Items = { "Dashboard", "Helmet (head-cam)" } };
    private readonly CheckBox fpsDisplay = new() { Text = "Frame rate display in the headset (Ctrl+F in the game)", AutoSize = true };
    private readonly CheckBox fpsFixed = new() { Text = "Frame rate display stays fixed in place (off: it follows your view)", AutoSize = true };
    private readonly CheckBox hudFollow = new() { Text = "The HUD follows your view (off: fixed in the cockpit)", AutoSize = true };
    private readonly FlowLayoutPanel hudParts = new() { AutoSize = true, MaximumSize = new Size(560, 0), WrapContents = true };
    private readonly CheckBox levelHorizon = new() { Text = "Keep the horizon level when recentring (Ctrl+Delete)", AutoSize = true };
    private readonly CheckBox diagnostics = new() { Text = "Diagnostic logging (larger logs, for bug reports)", AutoSize = true };
    private readonly CheckBox stereoOutside = new() { Text = "3D outside the cockpit too (chase cameras, flybys, replays)", AutoSize = true };
    private readonly ComboBox mirror = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Items = { "Right eye", "Left eye", "Both eyes" } };
    private readonly ComboBox runtime = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly Button runtimeBrowse = new() { Text = "Choose runtime .json…", AutoSize = true };
    private readonly Label runtimeSummary = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private readonly ListBox seats = new() { Height = 90, SelectionMode = SelectionMode.MultiExtended, IntegralHeight = false };
    private readonly Button seatReset = new() { Text = "Reset selected", AutoSize = true };
    private readonly Button seatResetAll = new() { Text = "Reset all", AutoSize = true };
    private readonly Button launchVr = new() { Text = "Launch VR", AutoSize = true };
    private readonly Button stopVr = new() { Text = "Stop VR", AutoSize = true, Visible = false };
    private readonly Button toggleVr = new() { Text = "3D / flat", AutoSize = true, Visible = false };
    private readonly Label vrButtonLabel = new() { AutoSize = true, Padding = new Padding(0, 6, 8, 0) };
    private readonly Button vrButtonSet = new() { Text = "Set…", AutoSize = true };
    private readonly Button vrButtonClear = new() { Text = "Clear", AutoSize = true };
    private DeviceButton? vrDevice;
    private readonly Button launchFlat = new() { Text = "Launch", AutoSize = true };
    private readonly Button restore = new() { Text = "Restore original files", AutoSize = true };
    private readonly Button defaults = new() { Text = "Restore defaults", AutoSize = true };
    private readonly Button openLogs = new() { Text = "Open logs", AutoSize = true };
    private readonly Button cleanUp = new() { Text = "Clean up…", AutoSize = true };
    private readonly ToolTip tips = new() { AutoPopDelay = 20000 };
    private readonly List<Section> sections = [];
    // The pages (tabs) and the sections on each; the simple view is the last, without a tab.
    private static readonly (string Title, string[] Sections)[] Pages =
    [
        ("Drive", ["Game", "Game profiles", "Direct start", "Photos", "DLSS 5 (monitor)"]),
        ("VR", ["VR runtime", "VR view"]),
        ("HUD & screens", ["Race HUD", "Menu screen", "Seat positions"]),
        ("Controls", ["Controls", "Telemetry"]),
        ("Setup", ["Settings profiles", "Logs", "Updates", "Launcher"]),
    ];
    private readonly List<(Panel Scroll, TableLayoutPanel Stack)> pageViews = [];
    private readonly (Panel Scroll, TableLayoutPanel Stack) simplePage = NewPage();
    private PageTabs tabs = null!;
    private readonly Button help = new() { Text = "Help / About", AutoSize = true };
    private readonly ComboBox look = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Items = { "Modern (the default)", "Classic (this one)" } };
    private readonly ComboBox profiles = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 260, MaxLength = SettingsProfiles.MaxName };
    private readonly Button profileSave = new() { Text = "Save", AutoSize = true };
    private readonly Button profileLoad = new() { Text = "Load", AutoSize = true };
    private readonly Button profileDelete = new() { Text = "Delete", AutoSize = true };
    private readonly Button profileImport = new() { Text = "Import…", AutoSize = true };
    private readonly Button profileExport = new() { Text = "Export…", AutoSize = true };
    private readonly CheckBox telemetryOn = new() { Text = "Send telemetry (UDP) for motion rigs and dashboards", AutoSize = true };
    private readonly TextBox telemetryIp = new() { Width = 160 };
    private readonly NumericUpDown telemetryPort = new() { Minimum = 1, Maximum = 65535, Width = 90 };
    private readonly ComboBox telemetryData = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300,
        Items = { "0: basic", "1: more", "2: more still", "3: full (SimHub and most tools)" } };
    private readonly Label telemetryNote = new() { AutoSize = true };
    private GameTelemetry? telemetryRead; // what the game's file held when it was read
    private readonly Button drivingButton = new() { Text = "Set up…", AutoSize = true };
    private readonly Label drivingSummary = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Padding = new Padding(6, 8, 0, 0) };
    private readonly CheckBox directStart = new() { Text = "Start straight into this Rally World event", AutoSize = true };
    private readonly ComboBox dsDiscipline = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsCountry = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsTrack = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsClass = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsCar = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly NumericUpDown dsLaps = new() { Minimum = 1, Maximum = 5, Value = 3, Width = 60 };
    private readonly ComboBox dsDifficulty = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ComboBox dsGearbox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly Button dsScan = new() { Text = LauncherState.ScanButton, AutoSize = true };
    private RallyWorldLists dsLists = new([], "", false);
    // Game profiles (DiRT's careers).
    private readonly Label gpHelp = new() { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0), Text = LauncherState.GameProfilesHelp };
    private readonly Label gpLive = new() { AutoSize = true, MaximumSize = new Size(640, 0), AccessibleName = "DiRT's save" };
    private readonly ListBox gpList = new() { Dock = DockStyle.Fill, Height = 96, IntegralHeight = false, AccessibleName = "Game profiles" };
    private readonly Button gpUse = new() { Text = "Use this profile", AutoSize = true };
    private readonly Button gpNew = new() { Text = "New profile…", AutoSize = true };
    private readonly Button gpRename = new() { Text = "Rename…", AutoSize = true };
    private readonly Button gpDelete = new() { Text = "Delete…", AutoSize = true };
    private readonly Button gpUndo = new() { Text = "Undo", AutoSize = true };
    private readonly Button gpOpen = new() { Text = "Open folder", AutoSize = true };
    private readonly Label gpUndoNote = new() { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0) };
    private readonly Label dsNote = new() { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0) };
    private readonly Label dsHelp = new() { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0), Text = LauncherState.DirectStartHelp };
    private string? launchError; // why the last launch did not start, or null
    private List<RallyDiscipline> rallyWorld = [];
    private bool dsFilling;
    // A list entry: DiRT's database name, shown as the game names it.
    private sealed record Choice(string Id, string Name) { public override string ToString() => Name; }
    private readonly CheckBox simpleView = new() { Text = "Simple view", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(12, 7, 3, 3) };
    // What the simple view keeps: these controls (and their row labels), in these sections.
    private readonly HashSet<Control> simpleControls = [];
    private readonly Dictionary<Control, Label> rowLabels = [];
    private static readonly string[] SimpleSections = ["Game", "VR runtime", "VR view", "Race HUD"];
    private readonly UpdatesPanel updates;
    private readonly ShortcutBox recenterKey = new(modifiers: true), panelKey = new(modifiers: false), vrKey = new(modifiers: true), fpsKey = new(modifiers: true), shotKey = new(modifiers: true);
    private readonly Label recenterButtonLabel = new() { AutoSize = true, Padding = new Padding(0, 6, 8, 0) };
    private readonly Button recenterButtonSet = new() { Text = "Set…", AutoSize = true };
    private readonly Button recenterButtonClear = new() { Text = "Clear", AutoSize = true };
    private readonly Label keyHelp = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    private DeviceButton? recenterDevice;
    private readonly Label layersLabel = new() { AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
    private readonly FlowLayoutPanel layersPanel = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };

    // The OpenXR add-ons (implicit API layers) that load into 32-bit games, each with "turn off for DiRT".
    private static void SelectPick(ComboBox box, string id) =>
        box.SelectedItem = box.Items.Cast<Pick>().FirstOrDefault(p => p.Id == id) ?? (box.Items.Count > 0 ? box.Items[0] : null);

    // The refresh rates the main monitor has at the chosen resolution (every rate for the game's own).
    private void FillMonitorRefresh(string keep)
    {
        var id = (monitorResolution.SelectedItem as Pick)?.Id ?? "";
        var rates = monitorModes.FirstOrDefault(m => m.Size.Id == id).Rates ?? monitorModes.SelectMany(m => m.Rates).Distinct().OrderDescending().ToList();
        monitorRefresh.Items.Clear();
        monitorRefresh.Items.Add(new Pick("0", "The game's setting"));
        foreach (var rate in rates) monitorRefresh.Items.Add(new Pick(rate.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{rate} Hz"));
        SelectPick(monitorRefresh, keep);
    }

    private void ShowLayers()
    {
        layersPanel.Controls.Clear();
        var layers = VrApiLayers.Installed32();
        layersLabel.Text = LauncherState.LayersText(layers.Count);
        foreach (var layer in layers)
        {
            var box = new CheckBox
            {
                Text = LauncherState.LayerLabel(layer),
                AutoSize = true,
                Checked = settings.DisabledLayers.Contains(layer.Name),
                Tag = layer.Name,
            };
            Tip(box, LauncherState.LayerTip(layer));
            box.CheckedChanged += (_, _) =>
            {
                settings.DisabledLayers.RemoveAll(name => name == layer.Name);
                if (box.Checked) settings.DisabledLayers.Add(layer.Name);
            };
            layersPanel.Controls.Add(box);
        }
    }
    private readonly Label status = new() { AutoSize = true, Padding = new Padding(0, 8, 0, 0) };

    public MainForm()
    {
        Text = $"{LauncherState.Title} {Updates.CurrentVersion}";
        Icon = Theme.AppIcon;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(560, 420);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(settings.WindowWidth >= 560 ? settings.WindowWidth : 680, settings.WindowHeight >= 420 ? settings.WindowHeight : 900);

        // Game
        var browse = new Button { Text = "Browse…", AutoSize = true };
        browse.Click += (_, _) => Browse();
        var game = Table();
        game.Controls.Add(folder, 0, 0);
        game.Controls.Add(browse, 1, 0);
        game.Controls.Add(build, 0, 1);
        game.SetColumnSpan(build, 2);
        Tip(folder, "The DiRT folder: the one with DiRT.exe (version 1.2.0.0, patch 1.22). The list has every install found (Steam libraries, installed programs, X:\\Games).");

        // VR runtime
        var runtimeTable = Table();
        Row(runtimeTable, "VR runtime", runtime, "The OpenXR runtime for DiRT. Default is Windows' active runtime; the others are used for DiRT only.");
        Span(runtimeTable, runtimeBrowse);
        Span(runtimeTable, runtimeSummary);
        Span(runtimeTable, layersLabel);
        Span(runtimeTable, layersPanel);
        ShowLayers();

        // VR view
        var view = Table();
        Row(view, "VR resolution", eyePercent, "The eye images' size, as a share of the headset's recommended size.");
        Row(view, "Field of view", fovPercent, "100 % is the headset's whole view. Less leaves the edges black and draws smaller eye images: faster.");
        Row(view, "Cockpit near clip", nearCm, "How close to your eyes the car's interior is still drawn in VR: leaning toward a pillar, the door or the roof no longer cuts into it. 10 cm: DiRT's own (9.5 cm).");
        Row(view, "Antialiasing", msaa, "MSAA for VR sessions (the game's own setting is put back after play). Off or 2x is much faster at the headset's eye size.");
        Span(view, eyeSize);
        vrQuality.Items.Add("The game's own settings");
        foreach (var preset in GraphicsQuality.Presets) vrQuality.Items.Add(preset.Label);
        Row(view, "VR quality", vrQuality, "A graphics preset for VR sessions, from DiRT's own presets (motion blur off). Written into DiRT's settings for the session and put back after play; the monitor keeps DiRT's own.");
        Span(view, qualityNote);
        var recommend = new Button { Text = "Recommend for this PC", AutoSize = true };
        var qualityButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        qualityButtons.Controls.AddRange([recommend, undoQuality]);
        Span(view, qualityButtons);
        Span(view, qualityStatus);
        Span(view, lastSession);
        ShowLastSession();
        vrQuality.SelectedIndexChanged += (_, _) =>
        {
            if (fillingQuality) return;
            var chosen = vrQuality.SelectedIndex <= 0 ? "" : GraphicsQuality.Presets[vrQuality.SelectedIndex - 1].Id;
            if (chosen == settings.VrQuality) return;
            qualityUndo = (settings.VrQuality, eyePercent.Value);
            settings.VrQuality = chosen;
            qualityStatus.Text = "";
            ShowQuality();
        };
        recommend.Click += (_, _) =>
        {
            settings.EyePercent = eyePercent.Value;
            ShowLastSession();
            var advice = Recommendation.For(LastVrSession.Load(), settings);
            if (advice.Changes)
            {
                qualityUndo = (settings.VrQuality, eyePercent.Value);
                settings.VrQuality = advice.Preset;
                eyePercent.Value = settings.EyePercent = advice.EyePercent;
            }
            qualityStatus.Text = advice.Reason + (advice.Changes ? " (Undo puts the settings back.)" : "");
            ShowQuality();
        };
        undoQuality.Click += (_, _) =>
        {
            if (qualityUndo is not { } undo) return;
            qualityUndo = null;
            settings.VrQuality = undo.Preset;
            eyePercent.Value = settings.EyePercent = undo.Eye;
            qualityStatus.Text = "Undone: the VR quality and resolution are back.";
            ShowQuality();
        };
        Row(view, "Game window in 3D shows", mirror, "What the game window on the monitor shows while the race is in 3D.");
        Span(view, cockpitStart, "Races start in the cockpit view chosen below; the game's own saved camera is left as it is.");
        Row(view, "Cockpit view", startView, "Helmet (the default): the driver's view with the arms on the steering wheel. Dashboard: the driver's seat without the helmet, closer to the wheel.");
        Span(view, hideDriver, "Your driver's body and arms are not drawn in VR (the race in 3D), so your own hands and legs are the only ones you see. Off: the game's driver.");
        Span(view, hideCodriver, "The co-driver beside you is not drawn in VR (the race in 3D).");
        Span(view, sharpVr, "DiRT blurs what is out of focus (the car before a race, camera changes) and with movement. In a headset that only looks soft, so in VR it is left out. The game on the monitor keeps its own effects.");
        Span(view, noBloomVr, "DiRT makes bright areas (the sky, the windscreen, lights) glow over what is next to them. In a headset that can look hazy and soft. The game on the monitor keeps its own effects.");
        Span(view, steadyCockpit, "In the car, the game's head bob, lean and shake no longer move your eyes: only the headset moves you.");
        Span(view, stereoOutside, "Chase cameras, flybys and replays in 3D too. Off: they are on the flat screen ahead of you.");
        Span(view, detailAllAround, "Buildings, trees, tyre walls and crowds stay in place when you look to the side or back. DiRT itself only keeps what is ahead of the car. Off: the game's choice (slightly less to draw).");
        Span(view, skipIntro, "The game starts at its title screen. No game file is changed; the credits still play.");
        Span(view, backgroundPlay, "DiRT keeps racing when another window is in front (a VR dashboard, a chat app, this launcher): no pause, and wheels keep their input and force feedback and the sound plays on. The keyboard only drives DiRT while it is in front. Off: DiRT pauses (in VR it keeps drawing).");
        Span(view, largeAddressAware, "4 GB of address space for DiRT in VR instead of 2 GB. DiRT.exe is put back after play.");
        Span(view, fpsDisplay, "Frame rate and frame times in the headset from the start. Ctrl+F switches it in the game.");
        Span(view, fpsFixed, "On: up and to the left of where you sit, like the HUD; look at it when you want it. Off: it stays in the corner of your view wherever you look. The in-game panel (Tab) changes it too.");

        // Race HUD
        var hud = Table();
        Row(hud, "Distance", hudDistance, "How far ahead of you the race HUD is.");
        Row(hud, "Width", hudWidth, "The race HUD's width.");
        Row(hud, "Height", hudHeight, "Above (positive) or below (negative) your eyes.");
        Span(hud, hudFollow, "On: the HUD stays at the same place ahead of your eyes wherever you look. Off: it stays put in the cockpit, ahead of where you sit. The in-game panel (Tab) changes it too.");
        foreach (var (id, label, tip) in LauncherSettings.HudParts)
        {
            var box = new CheckBox { Text = label, AutoSize = true, Tag = id, Margin = new Padding(0, 2, 12, 2) };
            tips.SetToolTip(box, tip);
            hudParts.Controls.Add(box);
        }
        Row(hud, "Shown", hudParts, "The parts of the race HUD to show (from the next race).");

        // Menu screen
        var screen = Table();
        Row(screen, "Distance", screenDistance, "How far ahead of you the flat screen is (menus, chase cameras, replays).");
        Row(screen, "Width", screenWidth, "The flat screen's width.");
        Row(screen, "Height", screenHeight, "How far above (or below) eye level the screen's middle is.");
        Row(screen, "Curve", screenCurve, "0 % is flat; 100 % bends the screen around you, every point as far from you as its middle. Needs a runtime with curved layers (SteamVR, VDXR, Oculus).");
        Span(screen, screenFollow, "When you look more than 30 degrees away from the menu screen, it turns after your view. Off: it stays where it was placed (recentre moves it).");

        // Seat positions
        var seatTable = Table();
        Span(seatTable, new Label
        {
            Text = "Saved per car in the game's VR settings panel (Tab). A car without its own seat uses the seat for all cars.",
            AutoSize = true,
        });
        seats.Dock = DockStyle.Fill;
        Span(seatTable, seats, "Seat positions saved in the game, per car.");
        var seatButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        seatButtons.Controls.AddRange([seatReset, seatResetAll]);
        Span(seatTable, seatButtons);
        Tip(seatReset, "Back to the game's camera position for the selected cars.");
        Tip(seatResetAll, "Back to the game's camera position for every car.");
        seatReset.Click += (_, _) => ResetSeats(seats.SelectedItems.Cast<SeatPosition>().Select(seat => seat.Car).ToList());
        seatResetAll.Click += (_, _) => ResetSeats(SeatPositions.Load().Select(seat => seat.Car).ToList());
        seats.SelectedIndexChanged += (_, _) => seatReset.Enabled = seats.SelectedItems.Count > 0;

        // Controls
        var controls = Table();
        var drivingRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = false };
        drivingRow.Controls.AddRange([drivingButton, drivingSummary]);
        Row(controls, "Driving controls", drivingRow, "Bind your wheel, pedals, shifter, controller or keys to DiRT's driving actions; they replace the game's own for each action you set, at the next launch.");
        drivingButton.Click += (_, _) =>
        {
            using var form = new DrivingControlsForm(DrivingControls.Load());
            if (form.ShowDialog(this) != DialogResult.OK) return;
            try { form.Result.Save(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { status.Text = "Driving controls not saved: " + error.Message; }
            ShowDriving();
        };
        ShowDriving();
        Row(controls, "Controller rumble", rumblePercent, "How strong an Xbox controller's rumble is: 100 % is the game's own, which is weak on a controller. More makes weak rumble stronger; full rumble stays full.");
        Row(controls, "Gearbox", dsGearbox, "Automatic or manual (sequential: DiRT 1 has no clutch or H-pattern) for every race of this launch; your profile's own setting is not changed. Your profile's: as set in DiRT's options.");
        Row(controls, "Wheel weight", ffbWeight, "How heavy a force feedback wheel feels: the game's steering forces and friction, percent of its own (100 %). DiRT 1 reads a changed copy of forcefeedback\\devicesetup.xml; the game folder is not changed.");
        Row(controls, "Wheel vibration", ffbEffects, "How strong a force feedback wheel's effects are (bumps, surfaces, impacts), percent of the game's own (100 %).");
        Row(controls, "Engine rumble", rumbleEngine, "Rumble from the engine on the controller you drive with: stronger as it revs, a pulse at the limiter. 0 % is off.");
        Row(controls, "Braking rumble", rumbleBraking, "Rumble when you brake, stronger with the brake and the speed, and a fast pulse when a wheel locks. 0 % is off.");
        Span(controls, levelHorizon, "Recentring turns the view to where you look but keeps the horizon level. Off: it also takes your head's tilt.");
        Row(controls, "Recentre", recenterKey, "Recentres the cockpit (or the menu screen). Click, then press the key with Ctrl, Alt or Shift if you want.");
        var button = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = true };
        button.Controls.AddRange([recenterButtonLabel, recenterButtonSet, recenterButtonClear]);
        Row(controls, "Recentre button", button, "A game controller's or wheel's button that recentres too. Set…, then press the button.");
        Row(controls, "VR settings panel", panelKey, "Opens and closes the in-game VR settings panel (a key without Ctrl, Alt or Shift).");
        foreach (var padButton in LauncherState.PanelPadButtons) panelPad.Items.Add(padButton.Name);
        Row(controls, "VR settings panel (controller)", panelPad, LauncherState.PanelPadHelp);
        Row(controls, "3D / flat screen", vrKey, "Switches the race between 3D and the flat screen.");
        var vrButtonRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = true };
        vrButtonRow.Controls.AddRange([vrButtonLabel, vrButtonSet, vrButtonClear]);
        Row(controls, "3D / flat button", vrButtonRow, "A game controller's or wheel's button that switches the race between 3D and the flat screen, as the key. Set…, then press the button.");
        vrButtonSet.Click += async (_, _) =>
        {
            vrButtonSet.Enabled = false;
            vrButtonLabel.Text = "Press the button on your controller or wheel (10 s)…";
            try
            {
                var found = await Joysticks.Capture(TimeSpan.FromSeconds(10), CancellationToken.None);
                if (found is not null) vrDevice = found;
                else status.Text = "No button was pressed (or no controller or wheel is connected).";
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { status.Text = error.Message; }
            finally
            {
                vrButtonSet.Enabled = true;
                ShowButton();
            }
        };
        vrButtonClear.Click += (_, _) => { vrDevice = null; ShowButton(); };
        Row(controls, "Frame rate display", fpsKey, "Shows or hides the frame rate in the headset.");
        Row(controls, "3D screenshot", shotKey, "In the cockpit: both eyes side by side in Pictures\\DiRT 1 VR (JPEG or PNG: see Photos).");
        recenterButtonSet.Click += async (_, _) => await CaptureButton();
        recenterButtonClear.Click += (_, _) => { recenterDevice = null; ShowButton(); };
        Span(controls, keyHelp);

        // Logs
        var logs = Table();
        Span(logs, diagnostics, "Off by default. On, a session on the monitor also logs the game's scene-render calls and cameras (VR sessions are not affected).");
        Span(logs, new Label { Text = LauncherState.LogsNote, AutoSize = true });
        var logButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        logButtons.Controls.AddRange([openLogs, cleanUp]);
        Span(logs, logButtons);
        Tip(openLogs, "Opens the newest session's log folder (launcher.log and proxy.log).");
        Tip(cleanUp, LauncherState.CleanupTip);
        openLogs.Click += (_, _) => OpenLogs();
        cleanUp.Click += (_, _) => CleanUp();

        // Photos
        var photoTable = Table();
        Span(photoTable, new Label { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0), Text = LauncherState.PhotoHelp });
        Span(photoTable, photoMode, "A free camera in a paused race, in VR and on the monitor. Off: P and the right-stick click do nothing extra.");
        Span(photoTable, photoJpeg, "Photo Mode's photos and the 3D screenshots (Ctrl+F12). Off: PNG.");
        Span(photoTable, photoCross, "For cross-eyed viewing; the file name ends in -CROSS. Off: left eye on the left (-SBS), for side-by-side viewers.");
        Span(photoTable, openPhotos, "Pictures\\DiRT 1 VR, in Explorer.");
        openPhotos.Click += (_, _) => { if (LauncherState.OpenPhotos() is { } problem) status.Text = problem; };

        // Monitor video
        var monitorTable = Table();
        Span(monitorTable, new Label { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0),
            Text = "For Launch (DiRT on the monitor, not VR). A choice is written into DiRT's own graphics settings just before Launch and stays as if chosen in the game's options; The game's setting leaves it as it is. VR sessions use their own (VR) and put these back afterwards." });
        monitorResolution.Items.Add(new Pick("", "The game's setting"));
        foreach (var (size, _) in monitorModes) monitorResolution.Items.Add(new Pick(size.Id, $"{size.Width} x {size.Height}"));
        foreach (var (id, label) in MonitorVideo.Displays) monitorDisplay.Items.Add(new Pick(id, label));
        foreach (var (id, label) in MonitorVideo.Vsyncs) monitorVsync.Items.Add(new Pick(id, label));
        foreach (var (level, label) in MonitorVideo.MsaaLevels) monitorMsaa.Items.Add(new Pick(level.ToString(System.Globalization.CultureInfo.InvariantCulture), label));
        foreach (var (id, label) in MonitorVideo.Qualities) monitorQuality.Items.Add(new Pick(id, label));
        monitorResolution.SelectedIndexChanged += (_, _) => FillMonitorRefresh((monitorRefresh.SelectedItem as Pick)?.Id ?? "0");
        Row(monitorTable, "Resolution", monitorResolution, "The monitor resolution DiRT runs at (the main monitor's modes).");
        Row(monitorTable, "Refresh rate", monitorRefresh, "The refresh rate for fullscreen (the rates the main monitor has at that resolution).");
        Row(monitorTable, "Display", monitorDisplay, "Fullscreen, or DiRT in a window at that resolution.");
        Row(monitorTable, "Vsync", monitorVsync, "On holds the frame rate to the monitor's refresh rate without tearing.");
        Row(monitorTable, "Antialiasing", monitorMsaa, "MSAA on the monitor.");
        Row(monitorTable, "Graphics quality", monitorQuality, "One of DiRT's own graphics presets (Low, Medium, High, Ultra), as its options menu sets them.");

        // DLSS 5 (monitor)
        var neuralTable = Table();
        Span(neuralTable, new Label { AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(640, 0),
            Text = "Experimental: NVIDIA's DLSS 5 neural rendering for a neural-rendered look in Photo Mode (N) and, if you like, while driving (F8 opens its panel). Needs an NVIDIA RTX card and your own copy of the runtime; DiRT 1 VR does not include or download it. On the monitor only (Launch), not in VR." });
        var neuralBrowse = new Button { Text = "Browse…", AutoSize = true };
        var neuralRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        neuralRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        neuralRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        neuralRow.Controls.Add(neuralFolder, 0, 0);
        neuralRow.Controls.Add(neuralBrowse, 1, 0);
        Row(neuralTable, "Runtime folder", neuralRow, "The folder with nvngx_dlssnr.dll (NVIDIA's DLSS 5 Neural Rendering runtime). Empty: off.");
        Span(neuralTable, neuralNote);
        Span(neuralTable, neuralLive, "Processes each race frame; the race HUD is drawn on top, sharp. F8 opens a panel to turn it off or change the look without leaving the race.");
        neuralStyle.Items.AddRange(NeuralRendering.Styles);
        Row(neuralTable, "Style", neuralStyle, "Natural (default), Standard or Cinematic.");
        Row(neuralTable, "Strength", neuralStrength, "How strongly the neural look is applied.");
        Row(neuralTable, "Local tone", neuralTone, "Local contrast and lighting changes.");
        Row(neuralTable, "Local detail", neuralDetail, "Fine texture detail.");
        Row(neuralTable, "Passes", neuralPasses, "Each extra pass runs the effect again on its own result: stronger and more stylised, another full pass of GPU time.");
        Row(neuralTable, "Mix with original", neuralMix, "Blends the result with the game's own picture; lower for a subtler look.");
        Row(neuralTable, "Resolution", neuralResolution, "Runs the effect on a smaller picture and adds its changes to the full-resolution frame: faster, the look gets softer.");
        Row(neuralTable, "Foveated centre", neuralFoveation, "0: off. 30-80 % of the width and height kept at full resolution in the centre while the edges use the Resolution above (only below 100 %).");
        void ShowNeural()
        {
            neuralNote.Text = NeuralRendering.Describe(neuralFolder.Text);
            var ready = NeuralRendering.Valid(neuralFolder.Text);
            foreach (Control c in new Control[] { neuralLive, neuralStyle, neuralStrength, neuralTone, neuralDetail, neuralPasses, neuralMix, neuralResolution, neuralFoveation })
                c.Enabled = ready;
        }
        neuralFolder.TextChanged += (_, _) => ShowNeural();
        neuralBrowse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Choose the folder with nvngx_dlssnr.dll", UseDescriptionForTitle = true };
            if (Directory.Exists(neuralFolder.Text)) dialog.InitialDirectory = neuralFolder.Text;
            if (dialog.ShowDialog(this) == DialogResult.OK) neuralFolder.Text = dialog.SelectedPath;
        };

        // Telemetry
        var telemetryTable = Table();
        Span(telemetryTable, telemetryOn, "DiRT's own telemetry output (Codemasters \"motion\" UDP), which the game has no menu for. Kept in the game's settings, in VR and on the monitor.");
        Row(telemetryTable, "Address", telemetryIp, "Where the packets go: 127.0.0.1 for a program on this PC (SimHub), or another PC's address.");
        Row(telemetryTable, "Port", telemetryPort, "SimHub and most tools listen on 20777.");
        Row(telemetryTable, "Detail", telemetryData, "How much each packet holds (the game's extradata). Most tools want 3.");
        Span(telemetryTable, telemetryNote);
        telemetryOn.CheckedChanged += (_, _) => { if (telemetryOn.Checked && telemetryData.SelectedIndex == 0) telemetryData.SelectedIndex = 3; };

        // Direct start
        var directTable = Table();
        Span(directTable, dsHelp);
        Span(directTable, directStart, "The mod sets the race below up inside DiRT and DiRT goes straight to it: no title screen, menus or key presses (about 20 seconds). VR and monitor.");
        Row(directTable, "Mode", dsMode, "Race: Rally World's single race against the field. Practice: the same event's shakedown, alone on the track. Time trial: Rally World's Time Trial, alone against the clock (rally stages and hill climbs too).");
        foreach (var (_, label) in LauncherSettings.DirectStartModes) dsMode.Items.Add(label);
        dsMode.SelectedIndexChanged += (_, _) =>
        {
            if (dsFilling || dsMode.SelectedIndex < 0) return;
            var chosen = LauncherSettings.DirectStartModes[dsMode.SelectedIndex].Value;
            if (chosen == settings.DirectStartModeId) return;
            CollectDirectStart(); // the picks of the mode it leaves
            settings.DirectStartMode = chosen;
            ShowDirectStart(); // the time trial has its own events
        };
        Row(directTable, "Discipline", dsDiscipline, "Rally World's disciplines your save has.");
        Row(directTable, "Country", dsCountry, "Where the event is.");
        Row(directTable, "Track", dsTrack, "The stage or circuit.");
        Row(directTable, "Car class", dsClass, "The class, then the car.");
        Row(directTable, "Car", dsCar, "Your car (its first livery).");
        Row(directTable, "Laps", dsLaps, "For circuits; rally stages and hill climbs run once.");
        Row(directTable, "Difficulty", dsDifficulty, "The field's pace and how much damage hurts, as on DiRT's difficulty screen (Rookie to Pro). DiRT's own: the difficulty DiRT has for the single race.");
        foreach (var (_, label) in LauncherSettings.Difficulties) dsDifficulty.Items.Add(label);
        foreach (var (_, label) in LauncherSettings.Gearboxes) dsGearbox.Items.Add(label);
        Span(directTable, dsNote);
        Span(directTable, dsScan, "Only needed when the save cannot be read directly: opens DiRT on the monitor for about a minute, reads the Rally World events in its menus, then closes.");
        dsScan.Click += async (_, _) => await ReadEvents();
        // Ticked before the events are known: read them first (then it stays ticked).
        directStart.CheckedChanged += async (_, _) =>
        {
            if (dsFilling || !directStart.Checked || rallyWorld.Count > 0) return;
            dsFilling = true;
            directStart.Checked = false;
            dsFilling = false;
            if (!dsLists.FromSave) await ReadEvents();
        };
        dsDiscipline.SelectedIndexChanged += (_, _) => FillDirectStart(dsDiscipline);
        dsCountry.SelectedIndexChanged += (_, _) => FillDirectStart(dsCountry);
        dsClass.SelectedIndexChanged += (_, _) => FillDirectStart(dsClass);

        // Game profiles
        var gameProfiles = Table();
        Span(gameProfiles, gpHelp);
        Span(gameProfiles, gpLive);
        Span(gameProfiles, gpList, "Your game profiles: each is a DiRT save kept by the launcher. IN USE is the one DiRT has now.");
        var gpButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = true };
        gpButtons.Controls.AddRange([gpUse, gpNew, gpRename, gpDelete, gpUndo, gpOpen]);
        Span(gameProfiles, gpButtons);
        Span(gameProfiles, gpUndoNote);
        Tip(gpUse, "Puts the chosen profile's save into DiRT (DiRT must be closed). DiRT's save goes back into its own profile first, and is backed up.");
        Tip(gpNew, "A new profile: a copy of DiRT's save, the same with everything unlocked, or a new career. DiRT's save is not changed.");
        Tip(gpDelete, "Moves the chosen profile to the Recycle Bin (not the one in use).");
        Tip(gpUndo, "Puts back DiRT's save from before the last change made here.");
        Tip(gpOpen, "The profiles and backups, in Explorer.");
        gpList.SelectedIndexChanged += (_, _) => ShowGameProfileButtons();
        gpUse.Click += (_, _) => GameProfileAction(UseGameProfile);
        gpNew.Click += (_, _) => GameProfileAction(NewGameProfile);
        gpRename.Click += (_, _) => GameProfileAction(RenameGameProfile);
        gpDelete.Click += (_, _) => GameProfileAction(DeleteGameProfile);
        gpUndo.Click += (_, _) => GameProfileAction(UndoSaveChange);
        gpOpen.Click += (_, _) => GameProfileAction(() =>
        {
            Directory.CreateDirectory(GameProfiles.Root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(GameProfiles.Root) { UseShellExecute = true })?.Dispose();
            return null;
        });

        // Profiles
        var profileTable = Table();
        Row(profileTable, "Profile", profiles, "Type a name and Save to keep the VR settings above under it; pick one and Load to use it again.");
        var profileButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = true };
        profileButtons.Controls.AddRange([profileSave, profileLoad, profileDelete, profileImport, profileExport]);
        Span(profileTable, profileButtons);
        Span(profileTable, new Label
        {
            Text = LauncherState.ProfileNote,
            AutoSize = true,
        });
        Tip(profileSave, "Saves the current VR settings under the typed name (replacing a profile of that name).");
        Tip(profileLoad, "Uses the chosen profile's VR settings.");
        Tip(profileExport, "Saves the chosen profile as a .json file, to share or keep.");
        Tip(profileImport, "Adds a profile from a .json file exported here.");
        profileSave.Click += (_, _) => SaveProfile();
        profileLoad.Click += (_, _) => LoadProfile();
        profileDelete.Click += (_, _) => DeleteProfile();
        profileImport.Click += (_, _) => ImportProfile();
        profileExport.Click += (_, _) => ExportProfile();
        profiles.TextChanged += (_, _) => ShowProfileButtons();
        ShowProfiles(null);

        // Launcher: its look, from the next start
        var lookTable = Table();
        Row(lookTable, "Look", look, "Modern: the new launcher. Classic: this one. The choice takes effect the next time the launcher opens (DiRT1VR.exe --classic or --modern chooses for one start).");
        Span(lookTable, new Label { Text = "Takes effect the next time the launcher opens.", AutoSize = true, ForeColor = SystemColors.GrayText });
        look.SelectedIndex = string.Equals(settings.LauncherUi, "classic", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        look.SelectedIndexChanged += (_, _) => { settings.LauncherUi = look.SelectedIndex == 1 ? "classic" : "modern"; SaveQuietly(); };

        // Updates
        updates = new UpdatesPanel(settings, () => folder.Text.Trim(), tips);
        updates.UpdateFound += found => { if (found is not null) status.Text = $"DiRT 1 VR {found.Tag} is available: see Updates."; };

        foreach (var (title, body) in new (string, Control)[]
                 {
                     ("Game", game), ("VR runtime", runtimeTable), ("VR view", view), ("Race HUD", hud), ("Menu screen", screen),
                     ("Seat positions", seatTable), ("Controls", controls), ("Telemetry", telemetryTable), ("Photos", photoTable), ("Monitor video", monitorTable), ("DLSS 5 (monitor)", neuralTable), ("Game profiles", gameProfiles), ("Direct start", directTable), ("Settings profiles", profileTable), ("Logs", logs), ("Updates", updates), ("Launcher", lookTable),
                 })
        {
            body.Dock = DockStyle.Fill;
            var section = new Section(title, body) { Dock = DockStyle.Fill };
            section.Collapsed = settings.CollapsedSections.Contains(title);
            section.CollapsedChanged += (_, _) =>
            {
                settings.CollapsedSections = sections.Where(s => s.Collapsed).Select(s => s.Title).ToList();
                SaveQuietly();
            };
            sections.Add(section);
            Theme.Apply(section);
        }

        // Pages, as rFactor1VR's launcher: what you do first (Drive), then the headset, what you see,
        // what you hold, and the launcher's own housekeeping. The simple view is one page of its own.
        foreach (var _ in Pages) pageViews.Add(NewPage());
        tabs = new PageTabs(Pages.Select(p => p.Title));
        tabs.Selected += ShowPage;

        Tip(simpleView, "Only the game folder, VR runtime, VR resolution, HUD distance and Launch. Untick for every setting.");
        simpleControls.UnionWith([folder, browse, build, runtime, runtimeBrowse, runtimeSummary, eyePercent, eyeSize, hudDistance]);
        simpleView.Checked = settings.SimpleView;
        simpleView.CheckedChanged += (_, _) =>
        {
            settings.SimpleView = simpleView.Checked;
            ShowSimple();
            SaveQuietly();
        };
        Tip(help, "Instructions, keys, What's new, version and links (F1).");
        help.Click += (_, _) =>
        {
            using var about = new AboutForm();
            about.ShowDialog(this);
        };
        Tip(launchVr, "Starts DiRT in the headset. The original files are put back when it ends.");
        Tip(launchFlat, "Starts DiRT on the monitor, without VR.");
        Tip(restore, "Puts the original game files back after a crash or a power cut.");
        Tip(stopVr, "Lets the headset go; DiRT goes on on the monitor.");
        Tip(toggleVr, "Switches the race between 3D and the flat screen.");
        stopVr.Click += (_, _) => status.Text = GameSession.Request("vr-stop") ? "Stop VR: the headset is let go; DiRT goes on on the monitor." : "No VR session is running yet.";
        toggleVr.Click += (_, _) => status.Text = GameSession.Request("vr-toggle") ? "The race switches between 3D and the flat screen." : "No VR session is running yet.";
        stopVr.Margin = toggleVr.Margin = new Padding(6, 6, 0, 6);
        Tip(defaults, "Every VR setting back to its default (not the game folder or the runtime).");
        launchVr.Click += async (_, _) => await Launch(vr: true);
        launchFlat.Click += async (_, _) => await Launch(vr: false);
        restore.Click += (_, _) => Restore();
        defaults.Click += (_, _) => RestoreDefaults();
        launchVr.Tag = "primary";
        launchVr.Font = Theme.Display(15);
        launchFlat.Font = Theme.Display(13);
        launchVr.Text = "LAUNCH VR";
        launchFlat.Text = "LAUNCH";
        launchVr.Padding = new Padding(18, 4, 18, 4);
        launchFlat.Padding = new Padding(12, 4, 12, 4);
        launchVr.Margin = new Padding(10, 0, 0, 0);
        launchFlat.Margin = new Padding(10, 0, 0, 0);
        launchVr.AccessibleName = "Launch VR";
        launchFlat.AccessibleName = "Launch on the monitor";
        restore.Margin = defaults.Margin = new Padding(6, 6, 0, 6);
        status.ForeColor = Theme.On ? Theme.Light : SystemColors.ControlText;
        var footer = new Footer(status, toggleVr, stopVr, restore, defaults, launchFlat, launchVr);
        var masthead = new Masthead(LauncherState.Title, LauncherState.Kicker);
        simpleView.Margin = new Padding(0, 8, 14, 0);
        help.Margin = new Padding(0);
        masthead.Tools.Controls.AddRange([simpleView, help]);

        foreach (var (scroll, _) in pageViews.Append(simplePage)) Controls.Add(scroll);
        Controls.Add(tabs);
        Controls.Add(masthead);
        Controls.Add(footer);
        BackColor = Theme.On ? Theme.Paper : SystemColors.Control;
        Font = Theme.On ? Theme.Body(10f) : Font;
        Theme.Apply(this);
        footer.Resize += (_, _) => status.MaximumSize = new Size(Math.Max(200, footer.ClientSize.Width - footer.GetColumnWidths()[1] - Theme.Px(this, 60)), 0);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F1) { e.Handled = true; help.PerformClick(); }
            else if (e.Control && e.KeyCode is >= Keys.D1 and <= Keys.D9 && !simpleView.Checked) { e.Handled = true; tabs.Select(e.KeyCode - Keys.D1); tabs.FocusCurrent(); }
            else if (e.Control && e.KeyCode == Keys.Tab && !simpleView.Checked) { e.Handled = true; tabs.Select((tabs.Current + (e.Shift ? tabs.Count - 1 : 1)) % tabs.Count); tabs.FocusCurrent(); }
        };
        Load += (_, _) => { foreach (var (scroll, stack) in pageViews.Append(simplePage)) FitWidth(scroll, stack); };
        // The keyboard starts on the page tabs (arrows change the page), or on the game folder in the simple view.
        Shown += (_, _) => { if (simpleView.Checked) folder.Focus(); else tabs.FocusCurrent(); };
        Shown += async (_, _) =>
        {
            // What's new, once after an update.
            if (settings.LastVersion is { } last && last != Updates.CurrentVersion && Changelog.Read() is not null)
            {
                using var about = new AboutForm(tab: 2);
                about.ShowDialog(this);
            }
            if (settings.LastVersion != Updates.CurrentVersion)
            {
                settings.LastVersion = Updates.CurrentVersion;
                SaveQuietly();
            }
            await updates.Start();
        };
        FormClosing += (_, e) =>
        {
            // During a session the launcher stays (hidden) until DiRT exits and the game folder is
            // put back, then closes by itself.
            if (sessionRunning && !closeAfterSession)
            {
                e.Cancel = true;
                closeAfterSession = true;
                Hide();
                return;
            }
            if (WindowState == FormWindowState.Normal)
            {
                settings.WindowWidth = Width;
                settings.WindowHeight = Height;
            }
            Collect();
            SaveQuietly();
        };

        var found = GameInstall.DetectAll();
        folder.Items.AddRange([.. found]);
        folder.Text = settings.GameFolder ?? found.FirstOrDefault() ?? "";
        ShowValues();
        foreach (var box in new[] { recenterKey, panelKey, vrKey, fpsKey, shotKey }) box.Changed += (_, _) => ShowKeyHelp();
        panelPad.SelectedIndexChanged += (_, _) => ShowKeyHelp();
        foreach (var choice in OpenXrRuntimes.Choices) runtime.Items.Add(OpenXrRuntimes.Label(choice));
        runtime.SelectedIndex = Math.Max(0, Array.IndexOf(OpenXrRuntimes.Choices, settings.Runtime));
        OpenXrRuntimes.OtherManifest = settings.OtherRuntimeManifest;
        runtime.SelectedIndexChanged += (_, _) => ShowRuntime();
        runtimeBrowse.Click += (_, _) => BrowseRuntime();
        ShowRuntime();
        folder.TextChanged += (_, _) => { Check(); ShowDirectStart(); ShowGameProfiles(null); };
        Check();
        ShowSeats();
        ShowSimple();
    }

    // The simple view hides the other sections, the other rows of the kept ones, and the buttons
    // besides Launch. A section stays as collapsed as it was.
    private static (Panel Scroll, TableLayoutPanel Stack) NewPage()
    {
        var stack = new TableLayoutPanel
        {
            ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Padding = new Padding(20, 4, 20, 16),
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Visible = false };
        scroll.Controls.Add(stack);
        scroll.Resize += (_, _) => FitWidth(scroll, stack);
        return (scroll, stack);
    }

    private void ShowPage(int index)
    {
        if (simpleView.Checked || index < 0 || index >= pageViews.Count) return;
        SuspendLayout();
        for (var i = 0; i < pageViews.Count; ++i) pageViews[i].Scroll.Visible = i == index;
        simplePage.Scroll.Visible = false;
        FitWidth(pageViews[index].Scroll, pageViews[index].Stack);
        ResumeLayout(true);
        if (settings.LauncherPage != index) { settings.LauncherPage = index; SaveQuietly(); }
    }

    private void ShowSimple()
    {
        var simple = simpleView.Checked;
        SuspendLayout();
        // The sections go to their pages, or the simple view's kept ones to its page.
        foreach (var (_, stack) in pageViews.Append(simplePage)) stack.Controls.Clear();
        if (simple)
        {
            foreach (var section in sections.Where(s => SimpleSections.Contains(s.Title))) simplePage.Stack.Controls.Add(section);
        }
        else
        {
            for (var i = 0; i < Pages.Length; ++i)
                foreach (var title in Pages[i].Sections) pageViews[i].Stack.Controls.Add(sections.First(s => s.Title == title));
        }
        foreach (var section in sections)
        {
            var keep = SimpleSections.Contains(section.Title);
            if (!keep || section.Body is not TableLayoutPanel table) continue;
            foreach (Control child in table.Controls)
            {
                var row = rowLabels.FirstOrDefault(pair => pair.Value == child).Key ?? child;
                child.Visible = !simple || simpleControls.Contains(row);
            }
        }
        // A runtime with OpenXR add-ons still shows them: they can keep VR from starting.
        if (simple) layersLabel.Visible = layersPanel.Visible = layersPanel.Controls.Count > 0;
        runtimeBrowse.Visible = SelectedRuntime == OpenXrRuntimes.Other; // as ShowRuntime has it
        defaults.Visible = !simple;
        restore.Visible = restore.Enabled; // only when an earlier session left files to put back
        tabs.Visible = !simple;
        if (simple)
        {
            foreach (var (scroll, _) in pageViews) scroll.Visible = false;
            simplePage.Scroll.Visible = true;
            FitWidth(simplePage.Scroll, simplePage.Stack);
        }
        else
        {
            var page = Math.Clamp(tabs.Current >= 0 ? tabs.Current : settings.LauncherPage, 0, pageViews.Count - 1);
            if (tabs.Current != page) tabs.Select(page); // ShowPage through the tab
            else ShowPage(page);
        }
        ResumeLayout(true);
    }

    private void ShowProfiles(string? select)
    {
        profiles.Items.Clear();
        profiles.Items.AddRange([.. SettingsProfiles.Names()]);
        profiles.Text = select ?? "";
        ShowProfileButtons();
    }

    private void ShowProfileButtons()
    {
        var name = profiles.Text.Trim();
        var exists = profiles.Items.Cast<string>().Any(item => string.Equals(item, name, StringComparison.OrdinalIgnoreCase));
        profileSave.Enabled = SettingsProfiles.ValidName(name);
        profileLoad.Enabled = profileDelete.Enabled = profileExport.Enabled = exists;
    }

    private void ProfileAction(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            status.Text = error.Message;
        }
    }

    private void SaveProfile() => ProfileAction(() =>
    {
        var name = profiles.Text.Trim();
        Collect();
        SettingsProfiles.Save(name, settings);
        ShowProfiles(name);
        status.Text = $"The VR settings are saved as profile \"{name}\".";
    });

    private void LoadProfile() => ProfileAction(() =>
    {
        var name = profiles.Text.Trim();
        settings.CopyVrSettings(SettingsProfiles.Load(name));
        ShowValues();
        SaveQuietly();
        status.Text = $"Profile \"{name}\" loaded.";
    });

    private void DeleteProfile() => ProfileAction(() =>
    {
        var name = profiles.Text.Trim();
        if (MessageBox.Show(this, $"Delete the profile \"{name}\"?", "DiRT 1 VR", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        SettingsProfiles.Delete(name);
        ShowProfiles(null);
        status.Text = $"Profile \"{name}\" deleted.";
    });

    private void ImportProfile() => ProfileAction(() =>
    {
        using var dialog = new OpenFileDialog { Filter = "DiRT 1 VR profile (*.json)|*.json", Title = "Import a settings profile" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var name = SettingsProfiles.Import(dialog.FileName);
        ShowProfiles(name);
        status.Text = $"Profile \"{name}\" imported: Load uses it.";
    });

    private void ExportProfile() => ProfileAction(() =>
    {
        var name = profiles.Text.Trim();
        using var dialog = new SaveFileDialog { Filter = "DiRT 1 VR profile (*.json)|*.json", FileName = name + ".json", Title = "Export a settings profile" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SettingsProfiles.Export(name, dialog.FileName);
        status.Text = $"Profile \"{name}\" exported to {dialog.FileName}.";
    });

    private static TableLayoutPanel Table()
    {
        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return table;
    }

    private void Row(TableLayoutPanel table, string label, Control control, string tip)
    {
        var name = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 8, 0) };
        // Label in the first (wide) column would push the control away: two columns of their own.
        if (table.ColumnStyles[0].SizeType == SizeType.Percent)
        {
            table.ColumnStyles[0] = new ColumnStyle(SizeType.AutoSize);
            table.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 100);
        }
        table.Controls.Add(name);
        rowLabels[control] = name;
        if (control is not ValueSlider) control.Anchor = AnchorStyles.Left;
        table.Controls.Add(control);
        Tip(name, tip);
        Tip(control, tip);
    }

    private void Span(TableLayoutPanel table, Control control, string? tip = null)
    {
        table.Controls.Add(control);
        table.SetColumnSpan(control, 2);
        if (tip is not null) Tip(control, tip);
    }

    private void Tip(Control control, string text)
    {
        if (control is ValueSlider slider) slider.SetToolTip(tips, text);
        else tips.SetToolTip(control, text);
    }

    private static void FitWidth(Panel scroll, Control stack)
    {
        var width = scroll.ClientSize.Width;
        stack.MinimumSize = stack.MaximumSize = new Size(Math.Max(300, width), 0);
        var text = Math.Max(200, width - 60);
        foreach (var label in Descendants(stack).OfType<Label>().Where(label => label.Parent is not ValueSlider)) label.MaximumSize = new Size(text, 0);
        foreach (var box in Descendants(stack).OfType<CheckBox>()) box.MaximumSize = new Size(text, 0);
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var grandchild in Descendants(child)) yield return grandchild;
        }
    }

    private void ShowQuality()
    {
        fillingQuality = true;
        vrQuality.SelectedIndex = GraphicsQuality.Find(settings.VrQuality) is { } preset ? GraphicsQuality.Rank(preset.Id) + 1 : 0;
        fillingQuality = false;
        qualityNote.Text = GraphicsQuality.Find(settings.VrQuality) is { } p
            ? GraphicsQuality.Describe(p) + " Written into DiRT's settings for VR sessions only; put back after play."
            : "DiRT's own graphics settings (its Options menu) in VR too.";
        undoQuality.Enabled = qualityUndo is not null;
    }

    private void ShowLastSession() => lastSession.Text = LastVrSession.Load()?.Describe() ?? "No measured VR session yet.";

    private void ShowValues()
    {
        ShowQuality();
        eyePercent.Value = settings.EyePercent;
        fovPercent.Value = Math.Clamp(settings.FovPercent, 70, 100);
        nearCm.Value = Math.Clamp(settings.NearCm, 2, 10);
        rumblePercent.Value = Math.Clamp(settings.RumblePercent, 100, 400);
        rumbleEngine.Value = Math.Clamp(settings.RumbleEngine, 0, 100);
        ffbWeight.Value = Math.Clamp(settings.FfbWeight, 0, 200);
        ffbEffects.Value = Math.Clamp(settings.FfbEffects, 0, 200);
        rumbleBraking.Value = Math.Clamp(settings.RumbleBraking, 0, 100);
        msaa.SelectedIndex = settings.Msaa switch { < 0 => 0, 0 or 1 => 1, 2 => 2, _ => 3 };
        eyeSize.Text = LauncherState.EyeSizeNote();
        ShowPlacement();
        stereoOutside.Checked = settings.StereoOutside;
        fpsDisplay.Checked = settings.FpsDisplay;
        fpsFixed.Checked = settings.FpsFixed;
        levelHorizon.Checked = settings.LevelHorizon;
        mirror.SelectedIndex = Math.Clamp(settings.Mirror, 0, 2);
        cockpitStart.Checked = settings.CockpitStart;
        startView.SelectedIndex = settings.StartView == "dashboard" ? 0 : 1;
        largeAddressAware.Checked = settings.LargeAddressAware;
        skipIntro.Checked = settings.SkipIntro;
        backgroundPlay.Checked = settings.BackgroundPlay;
        photoMode.Checked = settings.PhotoMode;
        SelectPick(monitorResolution, settings.MonitorResolution ?? "");
        FillMonitorRefresh(settings.MonitorRefresh.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SelectPick(monitorDisplay, settings.MonitorDisplay ?? "");
        SelectPick(monitorVsync, settings.MonitorVsync ?? "");
        SelectPick(monitorMsaa, (settings.MonitorMsaa is 0 or 2 or 4 ? settings.MonitorMsaa : -1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        SelectPick(monitorQuality, settings.MonitorQuality ?? "");
        photoJpeg.Checked = settings.PhotoJpeg;
        photoCross.Checked = settings.PhotoCross;
        neuralFolder.Text = settings.NeuralRuntimeFolder ?? "";
        neuralLive.Checked = settings.NeuralWhileDriving;
        neuralStyle.SelectedIndex = NeuralRendering.StyleIndex(settings.NeuralStyle);
        neuralStrength.Value = settings.NeuralStrength;
        neuralTone.Value = settings.NeuralTone;
        neuralDetail.Value = settings.NeuralDetail;
        neuralPasses.Value = settings.NeuralPasses;
        neuralMix.Value = settings.NeuralMix;
        neuralResolution.Value = settings.NeuralResolution;
        neuralFoveation.Value = settings.NeuralFoveation;
        detailAllAround.Checked = settings.DetailAllAround;
        ShowDirectStart();
        ShowGameProfiles(null);
        steadyCockpit.Checked = settings.SteadyCockpit;
        hideDriver.Checked = settings.HideDriver;
        hideCodriver.Checked = settings.HideCodriver;
        sharpVr.Checked = settings.SharpVr;
        noBloomVr.Checked = settings.NoBloomVr;
        diagnostics.Checked = settings.Diagnostics;
        recenterKey.Value = new Shortcut(settings.RecenterKey, settings.RecenterMods);
        panelKey.Value = new Shortcut(settings.PanelKey, 0);
        panelPad.SelectedIndex = LauncherState.PanelPadIndex(settings.PanelPadButton);
        vrKey.Value = new Shortcut(settings.VrKey, settings.VrMods);
        fpsKey.Value = new Shortcut(settings.FpsKey, settings.FpsMods);
        shotKey.Value = new Shortcut(settings.ShotKey, settings.ShotMods);
        recenterDevice = LauncherState.RecenterDevice(settings);
        vrDevice = LauncherState.VrDevice(settings);
        ShowButton();
    }

    private void ShowButton()
    {
        recenterButtonLabel.Text = recenterDevice?.ToString() ?? "(none)";
        recenterButtonClear.Enabled = recenterDevice is not null;
        vrButtonLabel.Text = vrDevice?.ToString() ?? "(none)";
        vrButtonClear.Enabled = vrDevice is not null;
        ShowKeyHelp();
    }

    private void ShowKeyHelp()
    {
        keyHelp.Text = LauncherState.KeyHelp(panelKey.Value, recenterKey.Value, recenterDevice, fpsKey.Value, shotKey.Value, vrKey.Value,
            LauncherState.PanelPadButtons[Math.Max(0, panelPad.SelectedIndex)].Mask);
    }

    private async Task CaptureButton()
    {
        recenterButtonSet.Enabled = false;
        recenterButtonLabel.Text = "Press the button on your controller or wheel (10 s)…";
        try
        {
            var found = await Joysticks.Capture(TimeSpan.FromSeconds(10), CancellationToken.None);
            if (found is not null) recenterDevice = found;
            else status.Text = "No button was pressed (or no controller or wheel is connected).";
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { status.Text = error.Message; }
        finally
        {
            recenterButtonSet.Enabled = true;
            ShowButton();
        }
    }

    private void Collect()
    {
        settings.GameFolder = folder.Text.Trim();
        settings.EyePercent = eyePercent.Value;
        settings.FovPercent = fovPercent.Value;
        settings.NearCm = nearCm.Value;
        settings.RumblePercent = rumblePercent.Value;
        settings.RumbleEngine = rumbleEngine.Value;
        settings.FfbWeight = ffbWeight.Value;
        settings.FfbEffects = ffbEffects.Value;
        settings.RumbleBraking = rumbleBraking.Value;
        settings.Msaa = msaa.SelectedIndex switch { 0 => -1, 1 => 0, 2 => 2, _ => 4 };
        settings.ScreenDistanceCm = screenDistance.Value;
        settings.ScreenWidthCm = screenWidth.Value;
        settings.ScreenHeightCm = screenHeight.Value;
        settings.ScreenCurvePercent = screenCurve.Value;
        settings.ScreenFollow = screenFollow.Checked;
        settings.HudDistanceCm = hudDistance.Value;
        settings.HudWidthCm = hudWidth.Value;
        settings.HudHeightCm = hudHeight.Value;
        settings.StereoOutside = stereoOutside.Checked;
        settings.FpsDisplay = fpsDisplay.Checked;
        settings.FpsFixed = fpsFixed.Checked;
        settings.HudFollow = hudFollow.Checked;
        settings.HudHidden = hudParts.Controls.OfType<CheckBox>().Where(b => !b.Checked).Select(b => (string)b.Tag!).ToList();
        settings.LevelHorizon = levelHorizon.Checked;
        settings.Mirror = Math.Max(0, mirror.SelectedIndex);
        settings.CockpitStart = cockpitStart.Checked;
        settings.StartView = startView.SelectedIndex == 0 ? "dashboard" : "head-cam";
        settings.LargeAddressAware = largeAddressAware.Checked;
        settings.SkipIntro = skipIntro.Checked;
        settings.BackgroundPlay = backgroundPlay.Checked;
        settings.PhotoMode = photoMode.Checked;
        settings.MonitorResolution = (monitorResolution.SelectedItem as Pick)?.Id ?? "";
        settings.MonitorRefresh = int.TryParse((monitorRefresh.SelectedItem as Pick)?.Id, out var hz) ? hz : 0;
        settings.MonitorDisplay = (monitorDisplay.SelectedItem as Pick)?.Id ?? "";
        settings.MonitorVsync = (monitorVsync.SelectedItem as Pick)?.Id ?? "";
        settings.MonitorMsaa = int.TryParse((monitorMsaa.SelectedItem as Pick)?.Id, out var level) ? level : -1;
        settings.MonitorQuality = (monitorQuality.SelectedItem as Pick)?.Id ?? "";
        settings.PhotoJpeg = photoJpeg.Checked;
        settings.PhotoCross = photoCross.Checked;
        settings.NeuralRuntimeFolder = string.IsNullOrWhiteSpace(neuralFolder.Text) ? null : neuralFolder.Text.Trim();
        settings.NeuralWhileDriving = neuralLive.Checked;
        settings.NeuralStyle = NeuralRendering.StyleValue(Math.Max(0, neuralStyle.SelectedIndex));
        settings.NeuralStrength = neuralStrength.Value;
        settings.NeuralTone = neuralTone.Value;
        settings.NeuralDetail = neuralDetail.Value;
        settings.NeuralPasses = neuralPasses.Value;
        settings.NeuralMix = neuralMix.Value;
        settings.NeuralResolution = neuralResolution.Value;
        settings.NeuralFoveation = neuralFoveation.Value;
        settings.DetailAllAround = detailAllAround.Checked;
        CollectDirectStart();
        settings.SteadyCockpit = steadyCockpit.Checked;
        settings.HideDriver = hideDriver.Checked;
        settings.HideCodriver = hideCodriver.Checked;
        settings.SharpVr = sharpVr.Checked;
        settings.NoBloomVr = noBloomVr.Checked;
        settings.Diagnostics = diagnostics.Checked;
        (settings.RecenterKey, settings.RecenterMods) = (recenterKey.Value.Key, recenterKey.Value.Mods);
        settings.PanelKey = panelKey.Value.Key;
        settings.PanelPadButton = LauncherState.PanelPadButtons[Math.Max(0, panelPad.SelectedIndex)].Mask;
        (settings.VrKey, settings.VrMods) = (vrKey.Value.Key, vrKey.Value.Mods);
        (settings.FpsKey, settings.FpsMods) = (fpsKey.Value.Key, fpsKey.Value.Mods);
        (settings.ShotKey, settings.ShotMods) = (shotKey.Value.Key, shotKey.Value.Mods);
        settings.RecenterDevice = recenterDevice?.Device;
        settings.RecenterButton = recenterDevice?.Button ?? 0;
        settings.VrDevice = vrDevice?.Device;
        settings.VrButton = vrDevice?.Button ?? 0;
        settings.Runtime = SelectedRuntime;
    }

    private void SaveQuietly()
    {
        try { settings.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void RestoreDefaults()
    {
        settings.RestoreDefaults();
        ShowValues();
        SaveQuietly();
        status.Text = "The VR settings are back to their defaults.";
    }

    private void CleanUp()
    {
        if (sessionRunning) return;
        var plan = Cleanup.Plan(folder.Text);
        if (CleanupDialog.Choose(this, plan) is not { Count: > 0 } chosen) return;
        status.Text = LauncherState.CleanupDone(Cleanup.Run(chosen, folder.Text));
        Check();
    }

    private void OpenLogs()
    {
        if (LauncherState.OpenLogs() is { } problem) status.Text = problem;
    }

    private void ShowSeats()
    {
        seats.Items.Clear();
        var (list, error) = LauncherState.Seats();
        foreach (var seat in list) seats.Items.Add(seat);
        if (error is not null) status.Text = error;
        if (seats.Items.Count == 0) seats.Items.Add(LauncherState.NoSeats);
        seats.Enabled = seatResetAll.Enabled = seats.Items[0] is SeatPosition;
        seatReset.Enabled = false;
    }

    private void ResetSeats(List<string> cars)
    {
        if (cars.Count == 0) return;
        status.Text = LauncherState.ResetSeats(cars);
        ShowSeats();
    }

    private void ShowRuntime()
    {
        runtimeBrowse.Visible = SelectedRuntime == OpenXrRuntimes.Other;
        runtimeSummary.Text = OpenXrRuntimes.Describe(SelectedRuntime);
    }

    private void BrowseRuntime()
    {
        using var dialog = new OpenFileDialog { Title = "Choose the OpenXR runtime's 32-bit manifest (.json)", Filter = "OpenXR runtime manifest (*.json)|*.json" };
        if (OpenXrRuntimes.OtherManifest is { } current && File.Exists(current)) dialog.InitialDirectory = Path.GetDirectoryName(current);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        OpenXrRuntimes.OtherManifest = settings.OtherRuntimeManifest = dialog.FileName;
        ShowRuntime();
    }

    private string SelectedRuntime => OpenXrRuntimes.Choices[Math.Max(0, runtime.SelectedIndex)];

    private void Browse()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose the DiRT folder (the one with DiRT.exe)", UseDescriptionForTitle = true };
        if (Directory.Exists(folder.Text)) dialog.InitialDirectory = folder.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath;
    }

    private void Check()
    {
        var check = LauncherState.Check(folder.Text);
        build.Text = check.BuildText;
        launchVr.Enabled = check.Known;
        launchFlat.Enabled = check.LooksLikeGame;
        directStart.Enabled = check.LooksLikeGame && (rallyWorld.Count > 0 || !dsLists.FromSave);
        restore.Enabled = check.Pending;
        restore.Visible = restore.Enabled;
        if (restore.Enabled) status.Text = GameCheck.PendingText;
        ShowTelemetry();
    }

    // The game's telemetry setting, shown as the file has it (read when the game folder is checked).
    private void ShowTelemetry()
    {
        telemetryRead = LauncherState.ReadTelemetry(folder.Text);
        var t = telemetryRead ?? LauncherState.TelemetryDefaults;
        telemetryOn.Checked = t.Enabled;
        telemetryIp.Text = t.Ip;
        telemetryPort.Value = Math.Clamp(t.Port, 1, 65535);
        telemetryData.SelectedIndex = Math.Clamp(t.ExtraData, 0, 3);
        foreach (var control in new Control[] { telemetryOn, telemetryIp, telemetryPort, telemetryData }) control.Enabled = telemetryRead is not null;
        telemetryNote.Text = LauncherState.TelemetryNote(telemetryRead is not null);
    }

    // Writes the telemetry choice into the game's settings when it changed. A note for the status, or null.
    private string? ApplyTelemetry()
    {
        return LauncherState.ApplyTelemetry(folder.Text, ref telemetryRead, telemetryOn.Checked, telemetryIp.Text, (int)telemetryPort.Value, telemetryData.SelectedIndex);
    }

    private void ShowDriving()
    {
        drivingSummary.Text = LauncherState.DrivingSummary();
    }

    private void ShowDirectStart()
    {
        dsLists = RallyWorld.Read(folder.Text, settings.TimeTrial);
        rallyWorld = dsLists.Disciplines;
        dsFilling = true;
        dsMode.SelectedIndex = Math.Max(0, Array.FindIndex(LauncherSettings.DirectStartModes, m => m.Value == settings.DirectStartModeId));
        dsFilling = false;
        dsDifficulty.Enabled = settings.DirectStartModeId == "race";
        dsLaps.Value = Math.Clamp(settings.DirectStartLaps, 1, 5);
        dsDifficulty.SelectedIndex = Math.Max(0, Array.FindIndex(LauncherSettings.Difficulties, d => d.Value == settings.DirectStartDifficulty));
        dsGearbox.SelectedIndex = Math.Max(0, Array.FindIndex(LauncherSettings.Gearboxes, g => g.Value == settings.Gearbox));
        var saved = settings.DirectStartChoice.Split('|');
        string Saved(int i) => saved.Length == 5 ? saved[i] : "";
        dsFilling = true;
        Fill(dsDiscipline, rallyWorld.Select(d => d.Id), Saved(0));
        dsFilling = false;
        FillDirectStart(dsDiscipline, saved.Length == 5 ? saved : null);
        dsFilling = true;
        directStart.Checked = settings.DirectStart && rallyWorld.Count > 0;
        dsFilling = false;
        // The lists show once the events are known; until then the tick reads them.
        foreach (Control c in new Control[] { dsDiscipline, dsCountry, dsTrack, dsClass, dsCar, dsLaps, dsDifficulty })
        {
            c.Visible = rallyWorld.Count > 0;
            if (rowLabels.TryGetValue(c, out var label)) label.Visible = c.Visible;
        }
        // The scan in DiRT is only the fallback, for when the save cannot be read directly.
        dsScan.Visible = GameInstall.LooksLikeGame(folder.Text) && !dsLists.FromSave;
        directStart.Enabled = GameInstall.LooksLikeGame(folder.Text) && (rallyWorld.Count > 0 || !dsLists.FromSave);
        dsNote.Text = dsLists.Note;
    }

    // Reads the events the save has unlocked (DiRT walks its menus and closes), once more if a key
    // was missed; then Direct start is ticked when it worked. Every outcome is said under it.
    private async Task ReadEvents()
    {
        string? error = null;
        directStart.Enabled = dsScan.Enabled = false;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            LauncherState.RemoveScanError();
            status.Text = dsNote.Text = attempt == 0 ? LauncherState.ScanStarted : LauncherState.ScanRetry;
            launchError = null;
            await Launch(vr: false, scan: true);
            error = LauncherState.ScanError();
            if (error is null && launchError is null && RallyWorld.Load().Count > 0) break;
            if (error is null) { error = launchError ?? "DiRT closed before they were read"; break; } // only a missed key is worth another go
        }
        if (error is null && RallyWorld.Load().Count > 0) settings.DirectStart = true;
        ShowDirectStart();
        status.Text = LauncherState.ScanFinished(rallyWorld.Count, error);
        if (error is not null) dsNote.Text = status.Text;
        directStart.Enabled = dsScan.Enabled = true;
        settings.Save();
    }

    private void Fill(ComboBox box, IEnumerable<string> ids, string? select)
    {
        box.Items.Clear();
        var texts = GameText.For(settings.GameFolder);
        foreach (var id in ids) box.Items.Add(new Choice(id, RallyWorld.Name(id, texts)));
        var index = box.Items.Cast<Choice>().ToList().FindIndex(c => c.Id == select);
        box.SelectedIndex = box.Items.Count == 0 ? -1 : Math.Max(0, index);
    }

    // The lists after `changed` follow it (keeping the saved picks when they are there).
    private void FillDirectStart(ComboBox changed, string[]? saved = null)
    {
        if (dsFilling) return;
        dsFilling = true;
        var discipline = rallyWorld.FirstOrDefault(d => d.Id == (dsDiscipline.SelectedItem as Choice)?.Id);
        if (changed == dsDiscipline)
        {
            Fill(dsCountry, discipline?.Countries.Select(c => c.Id) ?? [], saved?[1]);
            Fill(dsClass, discipline?.Classes.Select(c => c.Id) ?? [], saved?[3]);
        }
        if (changed == dsDiscipline || changed == dsCountry)
            Fill(dsTrack, discipline?.Countries.FirstOrDefault(c => c.Id == (dsCountry.SelectedItem as Choice)?.Id)?.Tracks ?? [], saved?[2]);
        if (changed == dsDiscipline || changed == dsClass)
            Fill(dsCar, discipline?.Classes.FirstOrDefault(c => c.Id == (dsClass.SelectedItem as Choice)?.Id)?.Cars ?? [], saved?[4]);
        dsFilling = false;
    }

    private void CollectDirectStart()
    {
        settings.DirectStartLaps = (int)dsLaps.Value;
        if (dsDifficulty.SelectedIndex >= 0) settings.DirectStartDifficulty = LauncherSettings.Difficulties[dsDifficulty.SelectedIndex].Value;
        if (dsGearbox.SelectedIndex >= 0) settings.Gearbox = LauncherSettings.Gearboxes[dsGearbox.SelectedIndex].Value;
        var picks = new[] { dsDiscipline, dsCountry, dsTrack, dsClass, dsCar }.Select(b => (b.SelectedItem as Choice)?.Id ?? "").ToArray();
        if (picks.All(p => p.Length > 0)) settings.DirectStartChoice = RallyWorld.Event(picks[0], picks[1], picks[2], picks[3], picks[4]);
        if (rallyWorld.Count > 0) settings.DirectStart = directStart.Checked;
    }

    private bool sessionRunning, closeAfterSession;

    private async Task Launch(bool vr, bool scan = false)
    {
        Collect();
        settings.Save();
        if (ApplyTelemetry() is { } telemetryProblem)
        {
            status.Text = launchError = telemetryProblem;
            return;
        }
        if (!scan && DrivingControls.MissingDevicesQuestion(Handle) is { } missing &&
            MessageBox.Show(this, missing, "Driving controls", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        launchVr.Enabled = launchFlat.Enabled = restore.Enabled = dsScan.Enabled = cleanUp.Enabled = false;
        sessionRunning = true;
        stopVr.Visible = toggleVr.Visible = vr && !scan;
        var progress = new Progress<string>(text => status.Text = text);
        try
        {
            var request = SessionRequests.From(settings, settings.GameFolder ?? "", vr, settings.Runtime, scan ? RallyWorld.PathName : null);
            var result = await GameSession.RunAsync(request, progress);
            if (!scan) status.Text = SessionRequests.Outcome(result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            status.Text = launchError = error.Message;
        }
        finally
        {
            if (!scan) dsScan.Enabled = true;
            stopVr.Visible = toggleVr.Visible = false;
            ShowLastSession();
            // What the in-game settings panel saved during the session.
            if (settings.MergePanel())
            {
                settings.Save();
                ShowPlacement();
            }
            ShowSeats();
            Check();
            // The race may have unlocked more, or DiRT made its first save.
            if (!scan) { ShowDirectStart(); ShowGameProfiles(null); }
            sessionRunning = false;
            cleanUp.Enabled = true;
            if (closeAfterSession) BeginInvoke(Close);
        }
    }

    // ---- Game profiles

    private sealed record ProfileEntry(GameProfile Profile, bool Active) { public override string ToString() => LauncherState.ProfileLine(Profile, Active); }
    private ProfileEntry? SelectedGameProfile => gpList.SelectedItem as ProfileEntry;

    private void ShowGameProfiles(string? select)
    {
        var active = GameProfiles.ActiveId;
        select ??= SelectedGameProfile?.Profile.Id;
        gpList.BeginUpdate();
        gpList.Items.Clear();
        foreach (var profile in GameProfiles.List()) gpList.Items.Add(new ProfileEntry(profile, profile.Id == active));
        var entries = gpList.Items.Cast<ProfileEntry>().ToList();
        var pick = entries.FindIndex(p => p.Profile.Id == select);
        if (pick < 0) pick = entries.FindIndex(p => p.Active);
        gpList.SelectedIndex = entries.Count == 0 ? -1 : Math.Max(0, pick);
        gpList.EndUpdate();
        gpList.Visible = entries.Count > 0;
        gpLive.Text = LauncherState.LiveSaveLine(folder.Text);
        gpUndoNote.Text = GameProfiles.LastChange is { } last ? $"Undo puts back DiRT's save from before: {last.What} ({last.When:g})." : "";
        gpUndoNote.Visible = gpUndoNote.Text.Length > 0;
        ShowGameProfileButtons();
    }

    private void ShowGameProfileButtons()
    {
        var game = GameInstall.LooksLikeGame(folder.Text);
        gpUse.Enabled = gpDelete.Enabled = SelectedGameProfile is { Active: false };
        gpRename.Enabled = SelectedGameProfile is not null;
        gpNew.Enabled = game;
        gpUndo.Enabled = game && GameProfiles.LastChange is not null;
    }

    // Every profile action: its outcome in the status line, the lists (and Direct start's events) shown again.
    private void GameProfileAction(Func<string?> action)
    {
        try { if (action() is { } done) status.Text = done; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            status.Text = error.Message;
        }
        ShowGameProfiles(null);
        ShowDirectStart();
    }

    private bool Confirm(string question) => MessageBox.Show(this, question, "DiRT 1 VR", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;

    private string? UseGameProfile()
    {
        if (SelectedGameProfile is not { } item) return null;
        if (!Confirm($"Put \"{item.Profile.Name}\" into DiRT?\n\nThe save DiRT has now goes back into its own profile (or is kept as a new one), and a backup is made first: Undo puts it back."))
            return null;
        return GameProfiles.Use(folder.Text, item.Profile);
    }

    private string? NewGameProfile()
    {
        var live = GameProfiles.Live(folder.Text, out _);
        if (GameProfileDialogs.NewProfile(this, live is null ? "New career" : $"{(live.Player.Length > 0 ? live.Player : "My save")} - everything unlocked", live is not null) is not { } answer)
            return null;
        var made = GameProfiles.Create(folder.Text, answer.Name, answer.Start);
        ShowGameProfiles(made.Id);
        return $"Made \"{made.Name}\". Use this profile puts it into DiRT.";
    }

    private string? RenameGameProfile()
    {
        if (SelectedGameProfile is not { } item || GameProfileDialogs.Text(this, "New name for this profile:", item.Profile.Name) is not { } name) return null;
        GameProfiles.Rename(item.Profile, name);
        return $"Renamed to \"{name.Trim()}\".";
    }

    private string? DeleteGameProfile()
    {
        if (SelectedGameProfile is not { } item) return null;
        if (!Confirm($"Move \"{item.Profile.Name}\" to the Recycle Bin?\n\nDiRT's own save is not touched. The Recycle Bin can restore it.")) return null;
        GameProfiles.Delete(item.Profile);
        return $"\"{item.Profile.Name}\" is in the Recycle Bin.";
    }

    private string? UndoSaveChange()
    {
        if (GameProfiles.LastChange is not { } last) return null;
        if (!Confirm($"Undo \"{last.What}\" ({last.When:g})?\n\nDiRT gets back the save it had before; the save it has now is backed up first.")) return null;
        return GameProfiles.Undo(folder.Text);
    }

    private void ShowPlacement()
    {
        screenDistance.Value = settings.ScreenDistanceCm;
        screenWidth.Value = settings.ScreenWidthCm;
        screenHeight.Value = settings.ScreenHeightCm;
        screenCurve.Value = settings.ScreenCurvePercent;
        screenFollow.Checked = settings.ScreenFollow;
        hudDistance.Value = settings.HudDistanceCm;
        hudWidth.Value = settings.HudWidthCm;
        hudHeight.Value = settings.HudHeightCm;
        hudFollow.Checked = settings.HudFollow;
        foreach (var box in hudParts.Controls.OfType<CheckBox>()) box.Checked = !settings.HudHidden.Contains((string)box.Tag!);
    }

    private void Restore()
    {
        status.Text = LauncherState.Restore(folder.Text);
        Check();
    }
}
