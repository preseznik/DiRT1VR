namespace DiRT1VR;

internal static class Program
{
    // Held while the launcher runs, so that the installer does not replace or remove it mid-session.
    public const string MutexName = "DiRT1VR.Launcher";

    [STAThread]
    private static int Main(string[] args)
    {
        // DiRT1VR.exe --recover-all: puts back what any unfinished session left in a game folder
        // (used by the uninstaller). Exit code 0 when nothing is left pending.
        if (args.Length > 0 && args[0] == "--recover-all") return RecoverAll();
        // DiRT1VR.exe --cleanup-plan <file> [game]: writes what Clean up would list (tests, support);
        // --cleanup-run <file> [game]: moves the entries Clean up ticks to the Recycle Bin and writes
        // what it did; --cleanup-uninstall: the uninstaller's, when the player chose to: all session
        // logs and downloaded installers (never settings, seats, controls or profiles).
        if (args.Length is 2 or 3 && args[0] is "--cleanup-plan" or "--cleanup-run") return CleanupCommand(args[0] == "--cleanup-run", args[1], args.Length == 3 ? args[2] : null);
        if (args.Length == 1 && args[0] == "--cleanup-uninstall")
        {
            var plan = Cleanup.Plan(null, everything: true);
            return Cleanup.Run(plan.Items.Where(item => item.Ticked && item.Kind is CleanupKind.Installer or CleanupKind.Download or CleanupKind.SessionLogs),
                null, everything: true).Problems.Count == 0 ? 0 : 3;
        }
        // DiRT1VR.exe --guard ...: started by a session (GameSession.StartGuard), never by hand.
        if (args.Length > 0 && args[0] == "--guard") return GameSession.Guard(args[1..]);
        // DiRT1VR.exe --runtimes <file>: writes what each VR runtime choice would use (support and tests).
        if (args.Length == 2 && args[0] == "--runtimes")
        {
            OpenXrRuntimes.OtherManifest = LauncherSettings.Load().OtherRuntimeManifest;
            File.WriteAllLines(args[1], OpenXrRuntimes.Choices.Select(choice => $"{OpenXrRuntimes.Label(choice)}: {OpenXrRuntimes.Describe(choice)}"));
            return 0;
        }
        using var mutex = new Mutex(false, MutexName);
        // Quick launch without the launcher window (as DiRT2VR's --no-ui): the saved settings, VR.
        if (args.Length > 0 && args[0] is "--launch" or "--no-ui") return Launch(args[1..]);
        // DiRT1VR.exe --driving-preview <game> <driving.json> <folder>: writes the ActionMap files a
        // session would put into the game (for checking them); the game folder is only read.
        if (args.Length == 4 && args[0] == "--driving-preview") return DrivingPreview(args[1], args[2], args[3]);
        // DiRT1VR.exe --driving-dialog <file> [classic]: opens the Driving controls dialog (the Modern
        // or Classic one) as it opens from the launcher, writes the devices it lists and its status
        // line into <file>, and closes it without saving (tests of an installed launcher);
        // DIRT1VR_DIALOG_SHOT=<png>: a picture of it too.
        if (args.Length is 2 or 3 && args[0] == "--driving-dialog") return DrivingDialog(args[1], args.Length == 3 && args[2] == "classic");
        // The window: the WPF launcher, or the WinForms one (Classic) when chosen. Both run the same Core.
        // If the WPF window cannot open (a broken graphics stack, a theme error), the Classic one
        // opens instead, and the reason is kept in the logs folder.
        if (!LauncherState.Classic(LauncherSettings.Load(), args))
        {
            try
            {
                Wpf.LauncherApp.Run();
                return 0;
            }
            catch (Exception error) when (!Wpf.LauncherApp.Shown)
            {
                try
                {
                    Directory.CreateDirectory(GameSession.LogDirectory);
                    File.WriteAllText(Path.Combine(GameSession.LogDirectory, "launcher-wpf-error.txt"), error.ToString());
                }
                catch (Exception logError) when (logError is IOException or UnauthorizedAccessException) { }
            }
        }
        ApplicationConfiguration.Initialize();
        System.Windows.Forms.Application.Run(new MainForm());
        return 0;
    }

    private static int CleanupCommand(bool run, string file, string? game)
    {
        var plan = Cleanup.Plan(game);
        var lines = plan.Items.Select(item => $"{(item.Ticked ? "x" : " ")} {item.Kind} {item.Bytes} {item.Path} | {item.What}").Concat(plan.Notes.Select(note => "note: " + note)).ToList();
        var code = 0;
        if (run)
        {
            var result = Cleanup.Run(plan.Items.Where(item => item.Ticked), game);
            lines.Add($"moved {result.Moved} {result.Bytes}");
            lines.AddRange(result.Problems.Select(problem => "problem: " + problem));
            code = result.Problems.Count == 0 ? 0 : 3;
        }
        File.WriteAllLines(file, lines);
        return code;
    }

    private static int DrivingDialog(string file, bool classic)
    {
        IEnumerable<string>? report = null;
        if (classic)
        {
            ApplicationConfiguration.Initialize();
            using var form = new DrivingControlsForm(new DrivingControls());
            var timer = new System.Windows.Forms.Timer { Interval = 2000 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                report = form.Report().ToList();
                if (Environment.GetEnvironmentVariable("DIRT1VR_DIALOG_SHOT") is { Length: > 0 } shot)
                {
                    using var bitmap = new System.Drawing.Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                    bitmap.Save(shot);
                }
                form.Close();
            };
            form.Shown += (_, _) => timer.Start();
            System.Windows.Forms.Application.Run(form);
        }
        else
        {
            var app = Wpf.LauncherApp.Create();
            var window = new Wpf.DrivingWindow(new DrivingControls()) { WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen };
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                report = window.Report().ToList();
                if (Environment.GetEnvironmentVariable("DIRT1VR_DIALOG_SHOT") is { Length: > 0 } shot && window.Content is System.Windows.FrameworkElement content)
                {
                    var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    picture.Render(content);
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
                    using var file = File.Create(shot);
                    png.Save(file);
                }
                window.Close();
            };
            window.ContentRendered += (_, _) => timer.Start();
            app.Run(window);
        }
        File.WriteAllLines(file, report ?? ["status: the dialog did not open"]);
        return report is null ? 1 : 0;
    }

    // DiRT1VR.exe --launch [--flat] [--game <folder>] [--runtime Default|VDXR|SteamVR|Oculus|Other]
    // [--runtime-manifest <json>] [--set <Setting>=<value>]... [--scan <file>]: one session without the window, with
    // the saved settings for the rest (--runtime-manifest alone means Other). --set changes one
    // launcher setting (a bool, number or text property of settings.json, e.g. SkipIntro=false) for
    // this session only; nothing is saved. Exit code: the game's, 2 when VR did not start, 3 when the
    // session could not start, 4 when DiRT crashed. --scan: the mod reads the player's Rally World lists
    // into <file> (the Direct start section's rallyworld.json) and closes DiRT, instead of a direct start.
    // --driving <json>: driving controls from that file instead of the saved driving-controls.json.
    private static bool SetOnce(LauncherSettings settings, string assignment)
    {
        var parts = assignment.Split('=', 2);
        var property = parts.Length == 2 ? typeof(LauncherSettings).GetProperty(parts[0].Trim()) : null;
        if (property is null || !property.CanWrite) return false;
        var text = parts[1].Trim();
        object? value = property.PropertyType == typeof(bool) ? bool.TryParse(text, out var b) ? b : null
            : property.PropertyType == typeof(int) ? int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null
            : property.PropertyType == typeof(string) ? text
            : property.PropertyType == typeof(List<string>) ? text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() : null;
        if (value is null) return false;
        property.SetValue(settings, value);
        return true;
    }

    private static int Launch(string[] args)
    {
        var settings = LauncherSettings.Load();
        var vr = true;
        var game = settings.GameFolder ?? GameInstall.Detect();
        var runtime = settings.Runtime;
        string? scan = null, driving = null;
        OpenXrRuntimes.OtherManifest = settings.OtherRuntimeManifest;
        for (var i = 0; i < args.Length; ++i)
        {
            if (args[i] is "--runtime" or "--game" or "--runtime-manifest" or "--set" or "--scan" or "--driving" && i + 1 >= args.Length) return 3;
            string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"{args[i - 1]} needs a value.");
            switch (args[i])
            {
                case "--flat": vr = false; break;
                case "--no-ui" or "--launch": break;
                case "--game": game = Value(); break;
                case "--runtime":
                    var name = Value();
                    runtime = OpenXrRuntimes.Choices.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? "?";
                    break;
                case "--runtime-manifest": OpenXrRuntimes.OtherManifest = Path.GetFullPath(Value()); runtime = OpenXrRuntimes.Other; break;
                case "--set": if (!SetOnce(settings, Value())) return 3; break;
                case "--scan": scan = Path.GetFullPath(Value()); break;
                case "--driving": driving = Path.GetFullPath(Value()); break;
                default: return 3;
            }
        }
        if (game is null || !OpenXrRuntimes.Valid(runtime)) return 3;
        try
        {
            var request = SessionRequests.From(settings, game, vr, runtime, scan, driving);
            var result = GameSession.RunAsync(request, new Progress<string>()).GetAwaiter().GetResult();
            // What the in-game settings panel saved, as after a session from the window (not for test runs with --set).
            if (!args.Contains("--set") && settings.MergePanel()) settings.Save();
            return result.VrProblem is not null ? 2 : result.Crash is not null ? 4 : result.ExitCode;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return 3;
        }
    }

    private static int DrivingPreview(string game, string json, string folder)
    {
        try
        {
            var files = DrivingControls.Load(Path.GetFullPath(json)).SessionFiles(game);
            if (files is not { } f) return 1;
            Directory.CreateDirectory(folder);
            foreach (var (name, content) in f.Maps) File.WriteAllText(Path.Combine(folder, Path.GetFileName(name)), content);
            File.WriteAllText(Path.Combine(folder, "actionMapPaths.xml"), f.Paths);
            File.WriteAllLines(Path.Combine(folder, "notes.txt"), f.Notes);
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Console.Error.WriteLine(error.Message);
            return 3;
        }
    }

    private static int RecoverAll()
    {
        if (!Directory.Exists(SessionJournal.Folder)) return 0;
        var failed = 0;
        foreach (var path in Directory.GetFiles(SessionJournal.Folder, "*.json"))
        {
            try
            {
                var journal = System.Text.Json.JsonSerializer.Deserialize<SessionJournal>(File.ReadAllText(path));
                if (journal is null || !GameSession.Recover(journal.Game, out var kept) || kept.Count == 0) continue;
                ++failed; // files changed since the session wrote them: left in place, journal kept
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                ++failed;
            }
        }
        return failed == 0 ? 0 : 1;
    }
}