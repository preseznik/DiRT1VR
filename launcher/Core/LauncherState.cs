using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DiRT1VR;

// What the game folder holds, for the launcher's Game section and its buttons.
internal sealed record GameCheck(bool LooksLikeGame, bool Known, string BuildText, bool Pending)
{
    public const string PendingText = "An earlier session did not finish. Click Restore original files, or launch again (it restores first).";
}

// The launcher's own logic that is not drawing: both UIs (Wpf\ and Classic\) show what these say,
// so they cannot tell the player different things.
internal static partial class LauncherState
{
    public const string Title = "DiRT 1 VR";
    public static string Kicker => $"Virtual reality for Colin McRae: DiRT  ·  {Updates.CurrentVersion}";

    public static GameCheck Check(string? game)
    {
        game = game?.Trim() ?? "";
        if (!GameInstall.LooksLikeGame(game)) return new(false, false, "DiRT.exe is not in this folder.", false);
        var pending = GameSession.Pending(game);
        try
        {
            var name = GameInstall.KnownBuild(game, out _);
            return new(true, name is not null,
                name is not null ? $"DiRT {name}: supported." : GameInstall.UnknownBuildText(game),
                pending);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new(true, false, "Cannot read DiRT.exe: " + error.Message, pending);
        }
    }

    // Restore original files: the status line it leaves.
    public static string Restore(string game)
    {
        try
        {
            return GameSession.Recover(game.Trim(), out var kept)
                ? kept.Count == 0 ? "Restored the original files." : string.Join(" ", kept)
                : "Nothing to restore.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return error.Message; }
    }

    // What the last VR session's renderer logged: the headset's recommended eye size and the size drawn.
    public static string EyeSizeNote()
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
                    var r = RecommendedSize().Match(line);
                    if (r.Success) recommended = r.Groups[1].Value;
                    var u = UsedSize().Match(line);
                    if (u.Success) used = u.Groups[1].Value;
                }
                if (recommended is null) continue;
                return $"Last VR session: the headset recommended {recommended} per eye; DiRT drew {used ?? recommended}.";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return "";
    }

    [GeneratedRegex(@"XR recommended eye size (\d+x\d+)")] private static partial Regex RecommendedSize();
    [GeneratedRegex(@"XR eye size (\d+x\d+)")] private static partial Regex UsedSize();

    // Open logs: the newest session's log folder in Explorer. A status line when there is none.
    public static string? OpenLogs()
    {
        var root = GameSession.LogDirectory;
        var newest = Directory.Exists(root) ? new DirectoryInfo(root).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault() : null;
        var target = newest?.FullName ?? (Directory.Exists(root) ? root : null);
        if (target is null) return "No logs yet: they are written when the game runs.";
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = false });
        return null;
    }

    // Photo Mode's photos and the 3D screenshots (screenshot.cpp).
    public static string PhotosFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "DiRT 1 VR");
    public const string PhotoHelp =
        "In a race, pause it and press P (or click the controller's right stick): a free camera, with the race frozen and the " +
        "menu and HUD hidden. Move with W A S D and E / Q (left stick, triggers), look with the mouse (right stick), " +
        "P or A saves a photo, Esc or B goes back to the pause menu. The panel lists every control; H or View hides it. " +
        "In VR you look around with the headset and photos hold both eyes side by side.";
    public static string? OpenPhotos()
    {
        Directory.CreateDirectory(PhotosFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{PhotosFolder}\"") { UseShellExecute = false });
        return null;
    }

    public static void OpenUrl(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });

    // The Xbox controller buttons that can open the VR settings panel (not the ones it uses: D-pad,
    // A, B, X, Y; nor Start, the game's pause). The game never sees the one chosen.
    public static readonly (string Name, int Mask)[] PanelPadButtons =
        [("None", 0), ("Back (View)", 0x20), ("Left stick click", 0x40), ("Right stick click", 0x80), ("LB", 0x100), ("RB", 0x200)];

    public static int PanelPadIndex(int mask) => Math.Max(0, Array.FindIndex(PanelPadButtons, b => b.Mask == mask));

    public const string PanelPadHelp = "The Xbox controller button that opens the VR settings panel and saves it. In the panel: D-pad or left stick to choose and change (hold: faster), A saves, B cancels, X or Y puts the setting back to its default. The game does not see this button, nor the panel's buttons while it is open.";

    public static string KeyHelp(Shortcut panel, Shortcut recenter, DeviceButton? device, Shortcut fps, Shortcut shot, Shortcut vr, int padButton = 0) =>
        $"In the game: {panel}" + (padButton != 0 ? $" or the controller's {PanelPadButtons[PanelPadIndex(padButton)].Name}" : "") +
        " opens the VR settings panel (seat, race HUD, menu screen; arrows or D-pad change, Enter or A saves, " +
        $"Esc or B cancels; what it saves shows up here next time). {recenter} recentres" +
        (device is null ? "" : $" (and {device})") + $", {fps} shows the frame rate, {shot} takes a 3D screenshot (Pictures\\DiRT 1 VR), {vr} switches " +
        "the race between 3D and the flat screen. Ctrl + numpad 8/2, 4/6, 9/3 move the seat, and Ctrl + numpad 5 puts it back. " +
        "Seats are kept per car.";

    public static DeviceButton? VrDevice(LauncherSettings settings) =>
        !string.IsNullOrEmpty(settings.VrDevice) && settings.VrButton is >= 1 and <= 32 ? new DeviceButton(settings.VrDevice, settings.VrButton) : null;

    public static DeviceButton? RecenterDevice(LauncherSettings settings) =>
        !string.IsNullOrEmpty(settings.RecenterDevice) && settings.RecenterButton is >= 1 and <= 32 ? new DeviceButton(settings.RecenterDevice, settings.RecenterButton) : null;

    public static string DrivingSummary()
    {
        var driving = DrivingControls.Load();
        return !driving.Enabled || driving.Bindings.Count == 0 ? "the game's own"
            : $"{driving.Bindings.Count} binding(s): " + string.Join(", ", driving.Bindings.Select(b => b.Device).Distinct());
    }

    // Direct start: what it does, and where the lists stand.
    public const string DirectStartHelp = "Launch goes straight from DiRT's start into the race, practice or time trial you pick here: the mod sets it up inside DiRT, with no menus and no key presses (about 20 seconds). In VR and on the monitor.";

    // A save in one line: "Player One · 0% complete · 6 of 76 unlocks".
    public static string SaveLine(SaveSummary save) =>
        $"{(save.Player.Length > 0 ? save.Player : "no name")} · {(save.Completion.Length > 0 ? save.Completion : "?")} complete · {save.Unlocked} of {save.Unlocks.Count} unlocks";

    public static string ProfileLine(GameProfile profile, bool active) =>
        profile.Name + "   —   " + (profile.Problem is not null ? "save not readable" : profile.Save is { } save ? SaveLine(save) : "new career") + (active ? "   ·   IN USE" : "");

    // What DiRT has now, for the Game profiles section.
    public static string LiveSaveLine(string? game)
    {
        if (!GameInstall.LooksLikeGame(game)) return "Choose the DiRT folder first (Game, above).";
        var live = GameProfiles.Live(game!, out var problem);
        if (problem is not null) return problem;
        var active = GameProfiles.ActiveId is { } id ? GameProfiles.List().FirstOrDefault(p => p.Id == id) : null;
        var from = active is null ? "" : $" (from \"{active.Name}\")";
        return live is null ? $"DiRT has no save: it starts a new career{from}." : $"DiRT's save now: {SaveLine(live)}{from}.";
    }

    public const string GameProfilesHelp = "Keep several DiRT careers and switch between them. Use puts a profile's save into DiRT (DiRT must be closed); the save DiRT had goes back into its own profile, and a backup is made first, so Undo can put it back.";

    public const string StartCopy = "A copy of the save DiRT has now";
    public const string StartUnlocked = "The save DiRT has now, with every car, track and championship unlocked";
    public const string StartNew = "A new career: DiRT asks for a profile name on its title screen and starts from 0%";

    public const string ScanButton = "Read the events in DiRT";
    public const string ScanStarted = "Reading the events your save has unlocked: DiRT opens on the monitor, walks its menus by itself and closes (about a minute). Do not type in DiRT's window meanwhile.";
    public const string ScanRetry = "Reading the events again (DiRT missed a key the first time)…";

    public static string ScanFinished(int disciplines, string? error) => error is null && disciplines > 0
        ? $"Read {disciplines} disciplines in DiRT. Pick the race under Direct start."
        : $"Could not read the events{(error is null ? "" : ": " + error)}. Try again; the session's logs (Setup, Logs) have the details.";

    // A failed scan's reason (the renderer wrote it), or null; RemoveScanError before a scan.
    public static string? ScanError()
    {
        try { return File.Exists(RallyWorld.ErrorPathName) ? File.ReadAllText(RallyWorld.ErrorPathName).Trim() : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
    public static void RemoveScanError()
    {
        try { File.Delete(RallyWorld.ErrorPathName); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // Seat positions saved in the game, for the list (none: one line saying so). Error: a status line.
    public static (List<SeatPosition> Seats, string? Error) Seats()
    {
        try { return (SeatPositions.Load().OrderBy(seat => seat.Car == SeatPosition.AllCars ? "" : seat.Car).ToList(), null); }
        catch (IOException error) { return ([], "Could not read the seat positions: " + error.Message); }
    }
    public const string NoSeats = "(none saved: the game's camera position)";

    public static string ResetSeats(IReadOnlyCollection<string> cars)
    {
        try
        {
            SeatPositions.Reset(cars.ToList());
            return cars.Count == 1 ? "Seat reset." : $"{cars.Count} seats reset.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Could not reset the seats: " + error.Message; }
    }

    // The game's telemetry setting as its file has it, or null when the file has none (or no game).
    public static GameTelemetry? ReadTelemetry(string? game) => GameInstall.LooksLikeGame(game) ? GameSettings.ReadTelemetry(game!.Trim()) : null;
    public static readonly GameTelemetry TelemetryDefaults = new(false, "127.0.0.1", 20777, 1, 3);
    public static string TelemetryNote(bool read) => read
        ? "Saved into the game's own settings when you launch."
        : "The game's hardware settings (hardwaresettings\\hardware_settings_config.xml) have no telemetry setting yet: start the game once.";

    // Writes the telemetry choice into the game's settings when it changed: null when fine (read
    // becomes what was written), else the status line why not.
    public static string? ApplyTelemetry(string game, ref GameTelemetry? read, bool enabled, string ip, int port, int extraData)
    {
        if (read is null) return null;
        var wanted = read with { Enabled = enabled, Ip = ip.Trim(), Port = port, ExtraData = Math.Max(0, extraData) };
        if (wanted == read) return null;
        if (!wanted.Valid) return $"Telemetry not changed: \"{wanted.Ip}\" is not an IPv4 address (or the port is not 1-65535).";
        try
        {
            if (!GameSettings.WriteTelemetry(game.Trim(), wanted)) return "Telemetry not changed: the game's settings file has no telemetry setting.";
            read = wanted;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Telemetry not changed: " + error.Message; }
    }

    public const string ProfileNote = "A profile holds the VR settings: view, HUD, menu screen, controls. The game folder, VR runtime and OpenXR add-ons stay as they are.";
    public static string LogsNote => $"The newest {LogCleanup.KeepNewest} sessions' logs always stay; older ones are removed after 30 days.";

    // Clean up: the dialog's words and the status line it leaves.
    public const string CleanupTip = "Lists what DiRT 1 VR left behind and no longer needs (old logs, downloaded installers, leftovers of an unfinished session) and moves what you tick to the Recycle Bin.";
    public const string CleanupIntro = "DiRT 1 VR no longer needs these. The ticked ones go to the Recycle Bin, where you can restore them. DiRT's saves and settings, and your DiRT 1 VR settings, seats, driving controls and game profiles, are never listed.";
    public const string CleanupNothing = "Nothing to clean up: DiRT 1 VR has left nothing it no longer needs.";
    public static string CleanupTotal(IEnumerable<CleanupItem> ticked) => ticked.ToList() is var list && list.Count > 0
        ? $"{list.Count} ticked, {Cleanup.FormatBytes(list.Sum(item => item.Bytes))}" : "Nothing ticked";
    public static string CleanupDone(Cleanup.Result result) =>
        (result.Moved > 0 ? $"Moved {result.Moved} item(s), {Cleanup.FormatBytes(result.Bytes)}, to the Recycle Bin." : "Nothing was moved.") +
        (result.Problems.Count > 0 ? " " + string.Join(" ", result.Problems) : "");

    // The OpenXR add-ons line above their list.
    public static string LayersText(int count) => count == 0
        ? "OpenXR add-ons: none load into 32-bit games."
        : "OpenXR add-ons that load into DiRT. If VR does not start or the picture is wrong, turn them off for DiRT (⚠: known to cause trouble in VR mods):";
    public static string LayerLabel(VrApiLayer layer) =>
        (layer.KnownTrouble || layer.Missing ? "⚠ " : "") + $"Off for DiRT: {layer.DisplayName}" + (layer.Missing ? " (DLL missing)" : "");
    public static string LayerTip(VrApiLayer layer) =>
        $"{layer.Name}: {layer.Description}\nTicked, DiRT starts with {layer.DisableVariable}=1, so this add-on stays out of DiRT only; other programs keep it.\nManifest: {layer.ManifestPath}";

    // The launcher's look: "modern" (WPF, the default) or "classic" (WinForms), at the next start.
    public static bool Classic(LauncherSettings settings, string[] args) =>
        args.Contains("--classic") || !args.Contains("--modern") && string.Equals(settings.LauncherUi, "classic", StringComparison.OrdinalIgnoreCase);
}
