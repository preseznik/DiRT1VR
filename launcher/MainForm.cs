namespace DiRT1VR;

// The launcher window: the game folder, VR settings, Launch VR / Launch, and Restore original files.
internal sealed class MainForm : Form
{
    private readonly LauncherSettings settings = LauncherSettings.Load();
    private readonly ComboBox folder = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly Label build = new() { AutoSize = true, Padding = new Padding(0, 4, 0, 4) };
    private readonly ValueSlider eyePercent = new(50, 150, 5, "%");
    private readonly ValueSlider fovPercent = new(70, 100, 5, "%");
    private readonly ValueSlider rumblePercent = new(100, 400, 25, "%");
    private readonly ComboBox msaa = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Items = { "The game's setting", "Off", "2x", "4x" } };
    private readonly Label eyeSize = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private readonly ValueSlider screenDistance = new(50, 1000, 10, "cm");
    private readonly ValueSlider screenWidth = new(50, 1000, 10, "cm");
    private readonly ValueSlider screenHeight = new(-200, 200, 5, "cm");
    private readonly ValueSlider screenCurve = new(0, 100, 10, "%");
    private readonly CheckBox screenFollow = new() { Text = "The screen turns after you when you look away from it", AutoSize = true };
    private readonly ValueSlider hudDistance = new(30, 1000, 10, "cm");
    private readonly ValueSlider hudWidth = new(10, 1000, 10, "cm");
    private readonly ValueSlider hudHeight = new(-100, 100, 1, "cm");
    private readonly CheckBox skipIntro = new() { Text = "Skip the intro movie", AutoSize = true };
    private readonly CheckBox largeAddressAware = new() { Text = "Large Address Aware in VR (4 GB; DiRT.exe is put back after play)", AutoSize = true };
    private readonly CheckBox steadyCockpit = new() { Text = "Steady cockpit camera (no head bob, lean or shake from the game)", AutoSize = true };
    private readonly CheckBox cockpitStart = new() { Text = "Start races in the cockpit", AutoSize = true };
    private readonly ComboBox startView = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Items = { "Dashboard", "Helmet (head-cam)" } };
    private readonly CheckBox fpsDisplay = new() { Text = "Frame rate display in the headset (Ctrl+F in the game)", AutoSize = true };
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
    private readonly Button launchFlat = new() { Text = "Launch", AutoSize = true };
    private readonly Button restore = new() { Text = "Restore original files", AutoSize = true };
    private readonly Button defaults = new() { Text = "Restore defaults", AutoSize = true };
    private readonly Button openLogs = new() { Text = "Open logs", AutoSize = true };
    private readonly ToolTip tips = new() { AutoPopDelay = 20000 };
    private readonly List<Section> sections = [];
    // The pages (tabs) and the sections on each; the simple view is the last, without a tab.
    private static readonly (string Title, string[] Sections)[] Pages =
    [
        ("Drive", ["Game", "Direct start"]),
        ("VR", ["VR runtime", "VR view"]),
        ("HUD & screens", ["Race HUD", "Menu screen", "Seat positions"]),
        ("Controls", ["Controls", "Telemetry"]),
        ("Setup", ["Profiles", "Logs", "Updates"]),
    ];
    private readonly List<(Panel Scroll, TableLayoutPanel Stack)> pageViews = [];
    private readonly (Panel Scroll, TableLayoutPanel Stack) simplePage = NewPage();
    private PageTabs tabs = null!;
    private readonly Button help = new() { Text = "Help / About", AutoSize = true };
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
    private readonly CheckBox directStart = new() { Text = "Start straight into this Rally World race", AutoSize = true };
    private readonly ComboBox dsDiscipline = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsCountry = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsTrack = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsClass = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox dsCar = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly NumericUpDown dsLaps = new() { Minimum = 1, Maximum = 5, Value = 3, Width = 60 };
    private readonly Button dsScan = new() { Text = "Read my Rally World lists", AutoSize = true };
    private readonly Label dsNote = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private List<RallyDiscipline> rallyWorld = [];
    private bool dsFilling;
    // A list entry: DiRT's database name, shown readable.
    private sealed record Choice(string Id) { public override string ToString() => RallyWorld.Pretty(Id); }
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
    private void ShowLayers()
    {
        layersPanel.Controls.Clear();
        var layers = VrApiLayers.Installed32();
        layersLabel.Text = layers.Count == 0
            ? "OpenXR add-ons: none load into 32-bit games."
            : "OpenXR add-ons that load into DiRT. If VR does not start or the picture is wrong, turn them off for DiRT (\u26A0: known to cause trouble in VR mods):";
        foreach (var layer in layers)
        {
            var box = new CheckBox
            {
                Text = (layer.KnownTrouble || layer.Missing ? "\u26A0 " : "") + $"Off for DiRT: {layer.DisplayName}" + (layer.Missing ? " (DLL missing)" : ""),
                AutoSize = true,
                Checked = settings.DisabledLayers.Contains(layer.Name),
                Tag = layer.Name,
            };
            Tip(box, $"{layer.Name}: {layer.Description}\nTicked, DiRT starts with {layer.DisableVariable}=1, so this add-on stays out of DiRT only; other programs keep it.\nManifest: {layer.ManifestPath}");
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
        Text = $"DiRT 1 VR {typeof(MainForm).Assembly.GetName().Version?.ToString(3)}";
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
        Tip(folder, "The DiRT folder: the one with DiRT.exe (version 1.2.0.0, patch 1.21). The list has every install found (Steam libraries, installed programs, X:\\Games).");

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
        Row(view, "Antialiasing", msaa, "MSAA for VR sessions (the game's own setting is put back after play). Off or 2x is much faster at the headset's eye size.");
        Span(view, eyeSize);
        Row(view, "Game window in 3D shows", mirror, "What the game window on the monitor shows while the race is in 3D.");
        Span(view, cockpitStart, "Races start in the cockpit view chosen below; the game's own saved camera is left as it is.");
        Row(view, "Cockpit view", startView, "Dashboard: the driver's seat without the helmet. Helmet: with the driver's arms, but on headsets with a wide outer view (Quest) the left eye can miss the steering wheel.");
        Span(view, steadyCockpit, "In the car, the game's head bob, lean and shake no longer move your eyes: only the headset moves you.");
        Span(view, stereoOutside, "Chase cameras, flybys and replays in 3D too. Off: they are on the flat screen ahead of you.");
        Span(view, skipIntro, "The game starts at its title screen. No game file is changed; the credits still play.");
        Span(view, largeAddressAware, "4 GB of address space for DiRT in VR instead of 2 GB. DiRT.exe is put back after play.");
        Span(view, fpsDisplay, "Frame rate and frame times in the headset from the start. Ctrl+F switches it in the game.");

        // Race HUD
        var hud = Table();
        Row(hud, "Distance", hudDistance, "How far ahead of you the race HUD is.");
        Row(hud, "Width", hudWidth, "The race HUD's width.");
        Row(hud, "Height", hudHeight, "Above (positive) or below (negative) your eyes.");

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
        Span(controls, levelHorizon, "Recentring turns the view to where you look but keeps the horizon level. Off: it also takes your head's tilt.");
        Row(controls, "Recentre", recenterKey, "Recentres the cockpit (or the menu screen). Click, then press the key with Ctrl, Alt or Shift if you want.");
        var button = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = true };
        button.Controls.AddRange([recenterButtonLabel, recenterButtonSet, recenterButtonClear]);
        Row(controls, "Recentre button", button, "A game controller's or wheel's button that recentres too. Set…, then press the button.");
        Row(controls, "VR settings panel", panelKey, "Opens and closes the in-game VR settings panel (a key without Ctrl, Alt or Shift).");
        Row(controls, "3D / flat screen", vrKey, "Switches the race between 3D and the flat screen.");
        Row(controls, "Frame rate display", fpsKey, "Shows or hides the frame rate in the headset.");
        Row(controls, "3D screenshot", shotKey, "In the cockpit: both eyes side by side as a PNG in Pictures\\DiRT 1 VR.");
        recenterButtonSet.Click += async (_, _) => await CaptureButton();
        recenterButtonClear.Click += (_, _) => { recenterDevice = null; ShowButton(); };
        Span(controls, keyHelp);

        // Logs
        var logs = Table();
        Span(logs, diagnostics, "Off by default. On, the renderer log also lists the game's scene-render calls and cameras.");
        Span(logs, new Label { Text = $"The newest {LogCleanup.KeepNewest} sessions' logs always stay; older ones are removed after 30 days.", AutoSize = true });
        Span(logs, openLogs);
        Tip(openLogs, "Opens the newest session's log folder (launcher.log and proxy.log).");
        openLogs.Click += (_, _) => OpenLogs();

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
        Span(directTable, directStart, "The mod presses the menu keys for you: title screen, main menu, Rally World, the race below, into the race. Keep your hands off the keyboard until it loads (about a minute). VR and monitor.");
        Row(directTable, "Discipline", dsDiscipline, "Rally World's disciplines your save has.");
        Row(directTable, "Country", dsCountry, "Where the event is.");
        Row(directTable, "Track", dsTrack, "The stage or circuit.");
        Row(directTable, "Car class", dsClass, "The class, then the car.");
        Row(directTable, "Car", dsCar, "Your car (its first livery).");
        Row(directTable, "Laps", dsLaps, "For circuit races; stages ignore it.");
        Span(directTable, dsScan, "Starts DiRT on the monitor, reads the single race lists your save offers (they grow as you unlock events) and closes it again: about a minute.");
        Span(directTable, dsNote);
        dsScan.Click += async (_, _) => await Launch(vr: false, scan: true);
        dsDiscipline.SelectedIndexChanged += (_, _) => FillDirectStart(dsDiscipline);
        dsCountry.SelectedIndexChanged += (_, _) => FillDirectStart(dsCountry);
        dsClass.SelectedIndexChanged += (_, _) => FillDirectStart(dsClass);

        // Profiles
        var profileTable = Table();
        Row(profileTable, "Profile", profiles, "Type a name and Save to keep the VR settings above under it; pick one and Load to use it again.");
        var profileButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = true };
        profileButtons.Controls.AddRange([profileSave, profileLoad, profileDelete, profileImport, profileExport]);
        Span(profileTable, profileButtons);
        Span(profileTable, new Label
        {
            Text = "A profile holds the VR settings: view, HUD, menu screen, controls. The game folder, VR runtime and OpenXR add-ons stay as they are.",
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

        // Updates
        updates = new UpdatesPanel(settings, () => folder.Text.Trim(), tips);
        updates.UpdateFound += found => { if (found is not null) status.Text = $"DiRT 1 VR {found.Tag} is available: see Updates."; };

        foreach (var (title, body) in new (string, Control)[]
                 {
                     ("Game", game), ("VR runtime", runtimeTable), ("VR view", view), ("Race HUD", hud), ("Menu screen", screen),
                     ("Seat positions", seatTable), ("Controls", controls), ("Telemetry", telemetryTable), ("Direct start", directTable), ("Profiles", profileTable), ("Logs", logs), ("Updates", updates),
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
        var footer = new Footer(status, restore, defaults, launchFlat, launchVr);
        var masthead = new Masthead("DiRT 1 VR", $"Virtual reality for Colin McRae: DiRT  ·  {Text["DiRT 1 VR ".Length..]}");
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
        FormClosing += (_, _) =>
        {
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
        foreach (var choice in OpenXrRuntimes.Choices) runtime.Items.Add(OpenXrRuntimes.Label(choice));
        runtime.SelectedIndex = Math.Max(0, Array.IndexOf(OpenXrRuntimes.Choices, settings.Runtime));
        OpenXrRuntimes.OtherManifest = settings.OtherRuntimeManifest;
        runtime.SelectedIndexChanged += (_, _) => ShowRuntime();
        runtimeBrowse.Click += (_, _) => BrowseRuntime();
        ShowRuntime();
        folder.TextChanged += (_, _) => Check();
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

    private void ShowValues()
    {
        eyePercent.Value = settings.EyePercent;
        fovPercent.Value = Math.Clamp(settings.FovPercent, 70, 100);
        rumblePercent.Value = Math.Clamp(settings.RumblePercent, 100, 400);
        msaa.SelectedIndex = settings.Msaa switch { < 0 => 0, 0 or 1 => 1, 2 => 2, _ => 3 };
        eyeSize.Text = EyeSizeNote();
        ShowPlacement();
        stereoOutside.Checked = settings.StereoOutside;
        fpsDisplay.Checked = settings.FpsDisplay;
        levelHorizon.Checked = settings.LevelHorizon;
        mirror.SelectedIndex = Math.Clamp(settings.Mirror, 0, 2);
        cockpitStart.Checked = settings.CockpitStart;
        startView.SelectedIndex = settings.StartView == "head-cam" ? 1 : 0;
        largeAddressAware.Checked = settings.LargeAddressAware;
        skipIntro.Checked = settings.SkipIntro;
        ShowDirectStart();
        steadyCockpit.Checked = settings.SteadyCockpit;
        diagnostics.Checked = settings.Diagnostics;
        recenterKey.Value = new Shortcut(settings.RecenterKey, settings.RecenterMods);
        panelKey.Value = new Shortcut(settings.PanelKey, 0);
        vrKey.Value = new Shortcut(settings.VrKey, settings.VrMods);
        fpsKey.Value = new Shortcut(settings.FpsKey, settings.FpsMods);
        shotKey.Value = new Shortcut(settings.ShotKey, settings.ShotMods);
        recenterDevice = !string.IsNullOrEmpty(settings.RecenterDevice) && settings.RecenterButton is >= 1 and <= 32
            ? new DeviceButton(settings.RecenterDevice, settings.RecenterButton) : null;
        ShowButton();
    }

    // What the last VR session's renderer logged: the headset's recommended eye size and the size drawn.
    private static string EyeSizeNote()
    {
        try
        {
            var root = GameSession.LogDirectory;
            if (!Directory.Exists(root)) return "";
            foreach (var folder in new DirectoryInfo(root).GetDirectories("*-vr").OrderByDescending(d => d.Name).Take(5))
            {
                var log = Path.Combine(folder.FullName, "proxy.log");
                if (!File.Exists(log)) continue;
                string? recommended = null, used = null;
                foreach (var line in File.ReadLines(log).Take(400))
                {
                    var r = System.Text.RegularExpressions.Regex.Match(line, @"XR recommended eye size (\d+x\d+)");
                    if (r.Success) recommended = r.Groups[1].Value;
                    var u = System.Text.RegularExpressions.Regex.Match(line, @"XR eye size (\d+x\d+)");
                    if (u.Success) used = u.Groups[1].Value;
                }
                if (recommended is null) continue;
                return $"Last VR session: the headset recommended {recommended} per eye; DiRT drew {used ?? recommended}.";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return "";
    }

    private void ShowButton()
    {
        recenterButtonLabel.Text = recenterDevice?.ToString() ?? "(none)";
        recenterButtonClear.Enabled = recenterDevice is not null;
        ShowKeyHelp();
    }

    private void ShowKeyHelp()
    {
        keyHelp.Text = $"In the game: {panelKey.Value} opens the VR settings panel (seat, race HUD, menu screen; arrows change, Enter saves, " +
                       $"Esc cancels; what it saves shows up here next time). {recenterKey.Value} recentres" +
                       (recenterDevice is null ? "" : $" (and {recenterDevice})") + $", {fpsKey.Value} shows the frame rate, {shotKey.Value} takes a 3D screenshot (Pictures\\DiRT 1 VR), {vrKey.Value} switches " +
                       "the race between 3D and the flat screen. Ctrl + numpad 8/2, 4/6, 9/3 move the seat, and Ctrl + numpad 5 puts it back. " +
                       "Seats are kept per car.";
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
        settings.RumblePercent = rumblePercent.Value;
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
        settings.LevelHorizon = levelHorizon.Checked;
        settings.Mirror = Math.Max(0, mirror.SelectedIndex);
        settings.CockpitStart = cockpitStart.Checked;
        settings.StartView = startView.SelectedIndex == 1 ? "head-cam" : "dashboard";
        settings.LargeAddressAware = largeAddressAware.Checked;
        settings.SkipIntro = skipIntro.Checked;
        CollectDirectStart();
        settings.SteadyCockpit = steadyCockpit.Checked;
        settings.Diagnostics = diagnostics.Checked;
        (settings.RecenterKey, settings.RecenterMods) = (recenterKey.Value.Key, recenterKey.Value.Mods);
        settings.PanelKey = panelKey.Value.Key;
        (settings.VrKey, settings.VrMods) = (vrKey.Value.Key, vrKey.Value.Mods);
        (settings.FpsKey, settings.FpsMods) = (fpsKey.Value.Key, fpsKey.Value.Mods);
        (settings.ShotKey, settings.ShotMods) = (shotKey.Value.Key, shotKey.Value.Mods);
        settings.RecenterDevice = recenterDevice?.Device;
        settings.RecenterButton = recenterDevice?.Button ?? 0;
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

    private void OpenLogs()
    {
        var root = GameSession.LogDirectory;
        var newest = Directory.Exists(root) ? new DirectoryInfo(root).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault() : null;
        var target = newest?.FullName ?? (Directory.Exists(root) ? root : null);
        if (target is null)
        {
            status.Text = "No logs yet: they are written when the game runs.";
            return;
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = false });
    }

    private void ShowSeats()
    {
        seats.Items.Clear();
        try
        {
            foreach (var seat in SeatPositions.Load().OrderBy(seat => seat.Car == SeatPosition.AllCars ? "" : seat.Car)) seats.Items.Add(seat);
        }
        catch (IOException error)
        {
            status.Text = "Could not read the seat positions: " + error.Message;
        }
        if (seats.Items.Count == 0) seats.Items.Add("(none saved: the game's camera position)");
        seats.Enabled = seatResetAll.Enabled = seats.Items[0] is SeatPosition;
        seatReset.Enabled = false;
    }

    private void ResetSeats(List<string> cars)
    {
        if (cars.Count == 0) return;
        try
        {
            SeatPositions.Reset(cars);
            status.Text = cars.Count == 1 ? "Seat reset." : $"{cars.Count} seats reset.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = "Could not reset the seats: " + error.Message;
        }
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

    private bool known;

    private void Check()
    {
        known = false;
        var game = folder.Text.Trim();
        if (!GameInstall.LooksLikeGame(game))
        {
            build.Text = "DiRT.exe is not in this folder.";
        }
        else
        {
            try
            {
                var name = GameInstall.KnownBuild(game, out _);
                known = name is not null;
                build.Text = known ? $"DiRT {name}: supported." : "This DiRT.exe is not a build DiRT 1 VR knows. It needs version 1.2.0.0 (patch 1.21). Launch works without VR.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                build.Text = "Cannot read DiRT.exe: " + error.Message;
            }
        }
        var game0 = GameInstall.LooksLikeGame(game);
        launchVr.Enabled = known;
        launchFlat.Enabled = game0;
        restore.Enabled = game0 && GameSession.Pending(game);
        restore.Visible = restore.Enabled;
        if (restore.Enabled) status.Text = "An earlier session did not finish. Click Restore original files, or launch again (it restores first).";
        ShowTelemetry();
    }

    // The game's telemetry setting, shown as the file has it (read when the game folder is checked).
    private void ShowTelemetry()
    {
        var game = folder.Text.Trim();
        telemetryRead = GameInstall.LooksLikeGame(game) ? GameSettings.ReadTelemetry(game) : null;
        var t = telemetryRead ?? new GameTelemetry(false, "127.0.0.1", 20777, 1, 3);
        telemetryOn.Checked = t.Enabled;
        telemetryIp.Text = t.Ip;
        telemetryPort.Value = Math.Clamp(t.Port, 1, 65535);
        telemetryData.SelectedIndex = Math.Clamp(t.ExtraData, 0, 3);
        foreach (var control in new Control[] { telemetryOn, telemetryIp, telemetryPort, telemetryData }) control.Enabled = telemetryRead is not null;
        telemetryNote.Text = telemetryRead is null
            ? "The game's hardware settings (hardwaresettings\\hardware_settings_config.xml) have no telemetry setting yet: start the game once."
            : "Saved into the game's own settings when you launch.";
    }

    // Writes the telemetry choice into the game's settings when it changed. A note for the status, or null.
    private string? ApplyTelemetry()
    {
        if (telemetryRead is null) return null;
        var wanted = telemetryRead with
        {
            Enabled = telemetryOn.Checked, Ip = telemetryIp.Text.Trim(), Port = (int)telemetryPort.Value, ExtraData = Math.Max(0, telemetryData.SelectedIndex),
        };
        if (wanted == telemetryRead) return null;
        if (!wanted.Valid) return $"Telemetry not changed: \"{wanted.Ip}\" is not an IPv4 address.";
        try
        {
            if (!GameSettings.WriteTelemetry(folder.Text.Trim(), wanted)) return "Telemetry not changed: the game's settings file has no telemetry setting.";
            telemetryRead = wanted;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Telemetry not changed: " + error.Message; }
    }

    private void ShowDriving()
    {
        var driving = DrivingControls.Load();
        drivingSummary.Text = !driving.Enabled || driving.Bindings.Count == 0 ? "the game's own"
            : $"{driving.Bindings.Count} binding(s): " + string.Join(", ", driving.Bindings.Select(b => b.Device).Distinct());
    }

    private void ShowDirectStart()
    {
        rallyWorld = RallyWorld.Load();
        dsLaps.Value = Math.Clamp(settings.DirectStartLaps, 1, 5);
        var saved = settings.DirectStartEvent.Split('|');
        string Saved(int i) => saved.Length == 5 ? saved[i] : "";
        dsFilling = true;
        Fill(dsDiscipline, rallyWorld.Select(d => d.Id), Saved(0));
        dsFilling = false;
        FillDirectStart(dsDiscipline, saved.Length == 5 ? saved : null);
        directStart.Checked = settings.DirectStart && rallyWorld.Count > 0;
        foreach (Control c in new Control[] { directStart, dsDiscipline, dsCountry, dsTrack, dsClass, dsCar, dsLaps }) c.Enabled = rallyWorld.Count > 0;
        dsNote.Text = rallyWorld.Count > 0
            ? $"From your save's lists ({File.GetLastWriteTime(RallyWorld.PathName):d}). Read them again after you unlock more."
            : "Read your Rally World lists first: they depend on what your save has unlocked.";
    }

    private static void Fill(ComboBox box, IEnumerable<string> ids, string? select)
    {
        box.Items.Clear();
        foreach (var id in ids) box.Items.Add(new Choice(id));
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
        var picks = new[] { dsDiscipline, dsCountry, dsTrack, dsClass, dsCar }.Select(b => (b.SelectedItem as Choice)?.Id ?? "").ToArray();
        if (picks.All(p => p.Length > 0)) settings.DirectStartEvent = RallyWorld.Event(picks[0], picks[1], picks[2], picks[3], picks[4]);
        if (rallyWorld.Count > 0) settings.DirectStart = directStart.Checked;
    }

    private async Task Launch(bool vr, bool scan = false)
    {
        Collect();
        settings.Save();
        if (ApplyTelemetry() is { } telemetryProblem)
        {
            status.Text = telemetryProblem;
            return;
        }
        launchVr.Enabled = launchFlat.Enabled = restore.Enabled = dsScan.Enabled = false;
        var progress = new Progress<string>(text => status.Text = text);
        try
        {
            var request = new SessionRequest(settings.GameFolder ?? "", vr, settings.EyePercent, settings.ScreenDistanceCm, settings.ScreenWidthCm,
                settings.HudDistanceCm, settings.HudWidthCm, settings.HudHeightCm, settings.StereoOutside, settings.CockpitStart, settings.SteadyCockpit, settings.LargeAddressAware, settings.FpsDisplay, settings.LevelHorizon, settings.Mirror, settings.Diagnostics, settings.Msaa, Renderer(scan), settings.Runtime, scan ? null : DrivingControls.Load());
            if (scan) status.Text = "Reading your Rally World lists: DiRT starts, walks its menus and closes (about a minute; keep your hands off the keyboard).";
            var result = await GameSession.RunAsync(request, progress);
            if (scan)
            {
                ShowDirectStart();
                status.Text = rallyWorld.Count > 0 ? $"Read {rallyWorld.Count} disciplines from your Rally World. Pick the race under Direct start." : "Could not read the Rally World lists: see the logs.";
                return;
            }
            status.Text = (result.VrProblem is { } problem ? problem + " " : "") + (result.Crash is { } crash ? crash + " " : "")
                + (result.VrProblem is null && result.Crash is null ? "Finished. " : "") + "The original files are back.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            status.Text = error.Message;
        }
        finally
        {
            dsScan.Enabled = true;
            // What the in-game settings panel saved during the session.
            if (settings.MergePanel())
            {
                settings.Save();
                ShowPlacement();
            }
            ShowSeats();
            Check();
        }
    }

    private Dictionary<string, string> Renderer(bool scan)
    {
        var renderer = settings.RendererEnvironment();
        if (!scan) return renderer;
        renderer.Remove("DIRT1VR_DIRECT_START");
        Directory.CreateDirectory(Path.GetDirectoryName(RallyWorld.PathName)!);
        renderer["DIRT1VR_DIRECT_SCAN"] = RallyWorld.PathName;
        return renderer;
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
    }

    private void Restore()
    {
        try
        {
            var game = folder.Text.Trim();
            status.Text = GameSession.Recover(game, out var kept)
                ? kept.Count == 0 ? "Restored the original files." : string.Join(" ", kept)
                : "Nothing to restore.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = error.Message;
        }
        Check();
    }
}
