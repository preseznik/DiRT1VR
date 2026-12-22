using System.Diagnostics;
using System.Globalization;

namespace DiRT1VR;

internal sealed record SessionRequest(string Game, bool Vr, int EyePercent, int ScreenDistanceCm, int ScreenWidthCm, int HudDistanceCm, int HudWidthCm, int HudHeightCm, bool StereoOutside, bool CockpitStart, bool SteadyCockpit, bool LargeAddressAware, bool FpsDisplay, bool LevelHorizon, int Mirror, bool Diagnostics, int Msaa, IReadOnlyDictionary<string, string> Renderer,
    string Runtime = OpenXrRuntimes.Default, DrivingControls? Driving = null)
{
    public MonitorVideoChoice? Monitor { get; init; } // monitor sessions: the video settings to write first
}

internal static class SessionRequests
{
    // A session with the saved settings. scan: the mod reads the Rally World lists into that file
    // and closes DiRT (no direct start, no driving controls); driving: controls from that file.
    public static SessionRequest From(LauncherSettings settings, string game, bool vr, string runtime, string? scan = null, string? driving = null)
    {
        var renderer = settings.RendererEnvironment();
        // With no save DiRT asks for a new profile on its title screen, which only the player can
        // answer: no direct start then.
        if (!File.Exists(Path.Combine(GameProfiles.LiveFolder(game), SaveSummary.UnlockRecord))) renderer.Remove("DIRT1VR_DIRECT_START");
        // The renderer sets the race up by the database's ids: no ids (no database, a name it does
        // not have), no direct start.
        if (renderer.TryGetValue("DIRT1VR_DIRECT_START", out var choice))
        {
            string? ids = null;
            try { ids = GameDatabase.Load(game).DirectStartIds(choice); } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
            if (ids is null) renderer.Remove("DIRT1VR_DIRECT_START");
            else renderer["DIRT1VR_DIRECT_IDS"] = ids;
        }
        if (scan is not null)
        {
            renderer.Remove("DIRT1VR_DIRECT_START");
            Directory.CreateDirectory(Path.GetDirectoryName(scan)!);
            renderer["DIRT1VR_DIRECT_SCAN"] = scan;
        }
        return new SessionRequest(game, vr, settings.EyePercent, settings.ScreenDistanceCm, settings.ScreenWidthCm,
            settings.HudDistanceCm, settings.HudWidthCm, settings.HudHeightCm, settings.StereoOutside, settings.CockpitStart, settings.SteadyCockpit,
            settings.LargeAddressAware, settings.FpsDisplay, settings.LevelHorizon, settings.Mirror, settings.Diagnostics, settings.Msaa, renderer, runtime,
            scan is null ? DrivingControls.Load(driving) : null) { Monitor = vr || scan is not null ? null : MonitorVideoChoice.From(settings) };
    }

    // The status line after a session.
    public static string Outcome(SessionResult result) =>
        (result.VrProblem is { } problem ? problem + " " : "") + (result.Crash is { } crash ? crash + " " : "")
        + (result.VrProblem is null && result.Crash is null ? "Finished. " : "") + "The original files are back.";
}

// How a session ended: the game's exit code, and why VR did not start when the renderer said so.
// Crash: a sentence naming the crash dump the renderer wrote into the session's log folder, or null.
internal sealed record SessionResult(int ExitCode, string? VrProblem, string? Crash = null);

// One play session: put the renderer into the game folder, start DiRT.exe with the renderer's
// settings in its environment, wait for it to close, and take the renderer out again.
internal static class GameSession
{
    public const string ProxyName = "d3d9.dll";

    public static string LogDirectory => Path.Combine(AppData.Root, "logs");

    // The renderer shipped next to the launcher (renderer\d3d9.dll), or null.
    public static string? ProxySource()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "renderer", ProxyName);
        return File.Exists(path) ? path : null;
    }

    public static bool Pending(string game) => File.Exists(SessionJournal.PathFor(game));

    // Puts back what an earlier session left (crash, killed launcher). False when nothing was pending.
    public static bool Recover(string game, out IReadOnlyList<string> kept)
    {
        kept = [];
        var journal = SessionJournal.Load(game);
        if (journal is null) return false;
        if (GameInstall.IsRunning(game)) throw new IOException("DiRT is still running from this folder. Close it, then restore the original files.");
        kept = journal.Restore();
        if (kept.Count == 0) SessionJournal.Delete(game);
        return true;
    }

    // The log folder of the VR session running now (null: none): the launcher's Stop VR and 3D / flat
    // buttons leave their requests there (vr_screen.cpp PollRequests).
    public static string? RunningVr { get; private set; }

    // Asks the running VR session to end VR (the game goes on on the monitor) or to switch the race
    // between 3D and the flat screen. False when no VR session runs.
    public static bool Request(string what)
    {
        if (RunningVr is not { } folder || what is not ("vr-stop" or "vr-toggle")) return false;
        try { File.WriteAllText(Path.Combine(folder, what + ".request"), ""); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    public static async Task<SessionResult> RunAsync(SessionRequest request, IProgress<string> status)
    {
        var game = Path.GetFullPath(request.Game);
        if (!GameInstall.LooksLikeGame(game)) throw new IOException($"{GameInstall.ExeName} is not in {game}.");
        if (GameInstall.IsRunning(game)) throw new IOException("DiRT is already running from this folder.");
        var proxy = ProxySource() ?? throw new IOException(@"The renderer (renderer\d3d9.dll) is missing next to DiRT1VR.exe. Reinstall DiRT 1 VR.");
        if (request.Vr && OpenXrRuntimes.Problem(request.Runtime) is { } runtimeProblem) throw new IOException(runtimeProblem);

        var pruned = LogCleanup.Prune(LogDirectory, DateTime.Now);
        var logFolder = Path.Combine(LogDirectory, $"{DateTime.Now:yyyyMMdd-HHmmss}-{(request.Vr ? "vr" : "flat")}");
        Directory.CreateDirectory(logFolder);
        using var log = new StreamWriter(Path.Combine(logFolder, "launcher.log")) { AutoFlush = true };
        void Note(string text) => log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");
        Note($"DiRT 1 VR {Updates.CurrentVersion}, session for {game}, {(request.Vr ? "VR" : "desktop")}");
        if (pruned.Count > 0) Note($"Removed {pruned.Count} old session log folder(s) and crash dumps: {string.Join(", ", pruned)}");

        if (Recover(game, out var leftovers))
        {
            Note("Restored the files of an earlier session first.");
            foreach (var line in leftovers) Note("  " + line);
        }
        var build = GameInstall.KnownBuild(game, out var hash);
        Note($"{GameInstall.ExeName} sha256 {hash}: {build ?? "unknown build"}" + (build is null ? $", FileVersion {GameInstall.TryFileVersion(game) ?? "none"}" : ""));
        if (build is null && request.Vr)
            throw new IOException(GameInstall.UnknownBuildText(game).Replace(" Launch works without VR.", " Or play without VR."));

        if (request.Vr)
        {
            Note("VR runtime: " + OpenXrRuntimes.Describe(request.Runtime));
            await Task.Run(() => SteamVrStart.Ensure(request.Runtime, Note, status.Report));
        }

        var target = SessionJournal.CheckRelative(game, ProxyName);
        if (File.Exists(target))
            throw new IOException($"Another {ProxyName} is in the game folder ({target}), probably from another mod. Move it out of the folder, then launch again.");

        status.Report("Preparing the game folder…");
        // No hardware settings file yet (DiRT's options were never saved): DiRT runs on its built-in
        // defaults (system\hardware_settings_config.xml), and the VR quality, antialiasing and monitor
        // video settings had nothing to write into. The game's own default file is put in place, as
        // DiRT would write it, and kept.
        if (GameSettings.SeedFromDefaults(game) is { } seeded) Note(seeded);
        // Monitor video: written as if chosen in DiRT's options (kept after the session).
        if (!request.Vr && request.Monitor is { Any: true } monitor)
        {
            try
            {
                foreach (var line in MonitorVideo.Apply(game, monitor)) Note("Monitor video: " + line);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                Note("Monitor video settings not applied (the game's own are used): " + error.Message);
            }
        }
        var resolution = request.Vr ? GameSettings.Read(game) : null;
        if (resolution is not null) Note($"Game resolution setting {resolution.Width}x{resolution.Height}; the headset's eye size is used while in VR.");
        // Large Address Aware (VR only): one header bit of DiRT.exe, set for the session and cleared
        // afterwards; the journal holds the original's hash, so Restore can always put it back.
        var laa = request.Vr && request.LargeAddressAware && GameInstall.LaaVariant(hash) is not null;
        // VR antialiasing (-1: the game's own setting): MSAA levels for the session, put back afterwards.
        var msaa = request.Vr && request.Msaa >= 0 ? GameSettings.ReadMultisampling(game) : null;
        // VR graphics quality (a preset; none: the game's own settings): written for the session, put back afterwards.
        Dictionary<string, string>? quality = null, qualityOriginal = null;
        GraphicsQuality.Preset? preset = null;
        if (request.Vr && request.Renderer.TryGetValue("DIRT1VR_VR_QUALITY", out var qualityId) && GraphicsQuality.Find(qualityId) is { } chosen)
        {
            try
            {
                quality = GraphicsQuality.Values(GraphicsQuality.Read(game), chosen);
                qualityOriginal = GraphicsQuality.ReadCurrent(game, quality.Keys) ?? throw new IOException("the game's settings file doesn't have each setting once");
                preset = chosen;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                Note($"VR quality {chosen.Label} not applied (the game's own settings are used): {error.Message}");
                quality = qualityOriginal = null;
            }
        }
        // Driving controls (launcher): ActionMap files for the session, the game's put back afterwards.
        (Dictionary<string, string> Maps, string Paths, List<string> Notes)? driving = null;
        try { driving = request.Driving?.SessionFiles(game); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Note("Driving controls not applied (the game's controls are used): " + error.Message);
        }
        var files = new List<JournalFile> { new(ProxyName, GameInstall.Sha256(proxy)) };
        ReplacedFile? pathsFile = null;
        var utf8 = new System.Text.UTF8Encoding(false);
        if (driving is { } d)
        {
            foreach (var (name, content) in d.Maps)
            {
                if (File.Exists(SessionJournal.CheckRelative(game, name))) throw new IOException($"{name} is already in the game folder: use Restore original files first.");
                files.Add(new(name, Hash(utf8.GetBytes(content))));
            }
            var original = File.ReadAllBytes(SessionJournal.CheckRelative(game, DrivingControls.PathsFile));
            pathsFile = new(DrivingControls.PathsFile, Convert.ToBase64String(original), Hash(utf8.GetBytes(d.Paths)));
        }
        var journal = new SessionJournal(game, DateTime.UtcNow, request.Vr, files, resolution, laa ? hash : null, msaa, pathsFile, qualityOriginal);
        journal.Save(); // before the files, so a crash in between is still undone
        File.Copy(proxy, target);
        Note($"Placed {ProxyName}.");
        if (driving is { } controls)
        {
            foreach (var (name, content) in controls.Maps) File.WriteAllBytes(SessionJournal.CheckRelative(game, name), utf8.GetBytes(content));
            File.WriteAllBytes(SessionJournal.CheckRelative(game, DrivingControls.PathsFile), utf8.GetBytes(controls.Paths));
            foreach (var line in controls.Notes) Note(line);
        }
        if (msaa is not null)
        {
            try
            {
                GameSettings.WriteMultisampling(game, name => name is "multisampling" or "back_buffer" or "colour_target" ? request.Msaa : 0);
                Note(request.Msaa > 1 ? $"Antialiasing {request.Msaa}x for this session." : "Antialiasing off for this session.");
            }
            catch (IOException error) { Note("Could not set the antialiasing: " + error.Message); }
        }
        if (quality is not null && preset is not null)
        {
            try
            {
                GraphicsQuality.Write(game, quality);
                Note($"VR quality {preset.Label} for this session.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Note("Could not set the VR quality: " + error.Message); }
        }
        if (laa)
        {
            try
            {
                GameInstall.SetLargeAddressAware(game, hash, true);
                Note($"{GameInstall.ExeName}: Large Address Aware for this session (4 GB of address space instead of 2 GB).");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Note($"{GameInstall.ExeName}: could not set Large Address Aware ({error.Message}); the game runs with 2 GB.");
            }
        }
        else if (request.Vr && request.LargeAddressAware)
            Note($"{GameInstall.ExeName}: Large Address Aware not applied (only for the known build).");

        try
        {
            // An oversized NVIDIA shader cache closes the 32-bit game while it loads (ShaderCache.cs).
            if (ShaderCache.Clear(ShaderCache.Folders()) is var cleared and > 0)
                Note($"Removed {cleared} oversized NVIDIA shader cache file(s) of DiRT (512 MB or more); the driver builds it again.");
            var start = new ProcessStartInfo(GameInstall.ExePath(game)) { WorkingDirectory = game, UseShellExecute = false };
            start.Environment["DIRT1VR_ACTIVE"] = "1";
            start.Environment["DIRT1VR_LOG_DIR"] = logFolder;
            foreach (var name in new[] { "DIRT1VR_SKIP_INTRO", "DIRT1VR_BACKGROUND_PLAY", "DIRT1VR_PHOTO_MODE", "DIRT1VR_PHOTO_JPEG", "DIRT1VR_PHOTO_CROSS", "DIRT1VR_RUMBLE", "DIRT1VR_RUMBLE_ENGINE", "DIRT1VR_RUMBLE_BRAKING", "DIRT1VR_GEARBOX", "DIRT1VR_FFB_WEIGHT", "DIRT1VR_FFB_EFFECTS", "DIRT1VR_DIRECT_START", "DIRT1VR_DIRECT_MODE", "DIRT1VR_DIRECT_IDS", "DIRT1VR_DIRECT_SCAN", "DIRT1VR_DIRECT_DIFFICULTY" }) // on the monitor too
                if (request.Renderer.TryGetValue(name, out var value)) start.Environment[name] = value;
            // DLSS 5 (monitor only): the game on D3D9On12, and the helper next to the renderer.
            var helper = Path.Combine(Path.GetDirectoryName(ProxySource() ?? "")!, NeuralRendering.HelperFile);
            if (!request.Vr && request.Renderer.ContainsKey("DIRT1VR_NEURAL_RUNTIME") && File.Exists(helper) &&
                File.Exists(Path.Combine(Path.GetDirectoryName(helper)!, NeuralRendering.ShimFile)))
            {
                foreach (var (name, value) in request.Renderer)
                    if (name.StartsWith("DIRT1VR_NEURAL_", StringComparison.Ordinal)) start.Environment[name] = value;
                start.Environment["DIRT1VR_NEURAL_HELPER"] = helper;
                start.Environment["DIRT1VR_D3D9ON12"] = "1";
                Note("DLSS 5 neural rendering available (the game runs on D3D9On12 for it).");
            }
            if (request.Vr)
            {
                start.Environment["DIRT1VR_VR"] = "1";
                start.Environment["DIRT1VR_D3D9ON12"] = "1";
                start.Environment["DIRT1VR_EYE_PERCENT"] = request.EyePercent.ToString(CultureInfo.InvariantCulture);
                start.Environment["DIRT1VR_SCREEN_CM"] = string.Create(CultureInfo.InvariantCulture, $"{request.ScreenDistanceCm},{request.ScreenWidthCm}");
                if (request.StereoOutside) start.Environment["DIRT1VR_STEREO_OUTSIDE"] = "1";
                start.Environment["DIRT1VR_COCKPIT_START"] = request.CockpitStart ? "1" : "0";
                start.Environment["DIRT1VR_STEADY_COCKPIT"] = request.SteadyCockpit ? "1" : "0";
                start.Environment["DIRT1VR_FPS"] = request.FpsDisplay ? "1" : "0";
                start.Environment["DIRT1VR_LEVEL_HORIZON"] = request.LevelHorizon ? "1" : "0";
                foreach (var (name, value) in request.Renderer) start.Environment[name] = value;
                start.Environment["DIRT1VR_MIRROR"] = Math.Clamp(request.Mirror, 0, 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
                // distance, width, drop (how far below eye level: the launcher's height, negated)
                start.Environment["DIRT1VR_HUD_CM"] = string.Create(CultureInfo.InvariantCulture, $"{request.HudDistanceCm},{request.HudWidthCm},{-request.HudHeightCm}");
                OpenXrRuntimes.Apply(start, request.Runtime);
            }
            // The probe lists the scene-render calls, but it hooks the functions the eye passes use: on the
            // monitor only, so Diagnostic logging never takes the 3D away from a VR session.
            if (request.Diagnostics && !request.Vr) start.Environment["DIRT1VR_PROBE"] = "1";
            status.Report("DiRT is running. Quit the game as usual to finish.");
            using var process = Process.Start(start) ?? throw new IOException("DiRT did not start.");
            Note($"Started DiRT.exe, process {process.Id}.");
            StartGuard(process.Id, game, journal.StartedUtc, logFolder, Note);
            if (request.Vr) RunningVr = logFolder;
            try { await process.WaitForExitAsync(); }
            finally { RunningVr = null; }
            Note($"DiRT exited with code {process.ExitCode}.");
            var problem = request.Vr ? VrProblem(Path.Combine(logFolder, "proxy.log"), request.Runtime, request.Renderer) : null;
            // No proxy.log at all: DiRT ran without the mod's renderer.
            if (!File.Exists(Path.Combine(logFolder, "proxy.log")))
                problem = File.Exists(target)
                    ? $"The mod's renderer ({ProxyName}) did not load into DiRT, so the game ran without it. An antivirus may have blocked it: allow {ProxyName} from the DiRT1VR folder, then launch again."
                    : $"The mod's renderer ({ProxyName}) was removed from the game folder while DiRT ran (often an antivirus quarantining it), so the game ran without it. Allow it in the antivirus, then launch again.";
            if (problem is not null) Note(problem);
            var crash = CrashNote(logFolder);
            if (crash is not null) Note(crash);
            return new SessionResult(process.ExitCode, problem, crash);
        }
        finally
        {
            status.Report("Restoring the original files…");
            await WaitForGameToClose(game);
            var notes = new List<string>();
            var kept = journal.Restore(notes);
            foreach (var line in notes.Concat(kept)) Note(line);
            if (kept.Count == 0) SessionJournal.Delete(game);
            Note("Restored the original files.");
        }
    }

    // A second, windowless DiRT1VR.exe (--guard) that outlives the launcher: when DiRT has exited
    // and this launcher is gone (closed, killed, crashed) without putting the game folder back, the
    // guard does it, so DiRT is never left with the session's files. While the launcher runs, the
    // launcher restores as before and the guard only waits.
    private static void StartGuard(int gamePid, string game, DateTime started, string logFolder, Action<string> note)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null || !Path.GetFileName(exe).Equals("DiRT1VR.exe", StringComparison.OrdinalIgnoreCase)) return; // tests host Core elsewhere
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in new[] { "--guard", gamePid.ToString(System.Globalization.CultureInfo.InvariantCulture),
                         Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), game,
                         started.ToString("O", System.Globalization.CultureInfo.InvariantCulture), logFolder })
                start.ArgumentList.Add(argument);
            using var guard = Process.Start(start);
            note($"Restore guard started (process {guard?.Id}): it puts the files back if the launcher closes before DiRT does.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            note("Restore guard not started: " + error.Message);
        }
    }

    // DiRT1VR.exe --guard <DiRT pid> <launcher pid> <game> <session start, round-trip UTC> <log folder>.
    // Exit code 0: nothing left to do or restored; 3: could not restore (the launcher's Restore
    // original files button, or its next launch, still can).
    public static int Guard(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[0], out var gamePid) || !int.TryParse(args[1], out var launcherPid)) return 3;
        var game = args[2];
        var logFolder = args[4];
        if (!DateTime.TryParse(args[3], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var started)) return 3;
        void Note(string text)
        {
            try { File.AppendAllText(Path.Combine(logFolder, "launcher.log"), $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}"); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        bool Ours() => SessionJournal.Load(game) is { } journal && journal.StartedUtc == started; // not a later session's
        static Process? Open(int pid)
        {
            try { return Process.GetProcessById(pid); }
            catch (ArgumentException) { return null; } // already gone
        }
        using (var dirt = Open(gamePid)) dirt?.WaitForExit();
        using (var launcher = Open(launcherPid))
            while (launcher is { HasExited: false } && Ours()) Thread.Sleep(1000); // the launcher restores itself
        if (!Ours()) return 0;
        for (var i = 0; i < 50 && GameInstall.IsRunning(game); ++i) Thread.Sleep(200); // a second DiRT process for a moment
        try
        {
            Note($"DiRT exited after the launcher closed; the restore guard puts the original files back.");
            if (!Recover(game, out var kept)) return 0;
            foreach (var line in kept) Note("  " + line);
            Note(kept.Count == 0 ? "Restored the original files." : "Some files were kept (see above); Restore original files in the launcher shows them.");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Note("The restore guard could not put the files back: " + error.Message + " Open the launcher and use Restore original files.");
            return 3;
        }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

    // The renderer writes DiRT-<pid>.dmp into the session's log folder when DiRT crashes.
    internal static string? CrashNote(string logFolder)
    {
        var dump = Directory.Exists(logFolder) ? Directory.GetFiles(logFolder, "DiRT-*.dmp").FirstOrDefault() : null;
        if (dump is null) return null;
        var note = $"DiRT crashed. A crash report is in {dump} (with proxy.log beside it); attach both when you report the problem.";
        if (CrashedIn(Path.Combine(logFolder, "proxy.log"), "RuntimeIPCServiceClient_32.dll", "LibOVRRT"))
            return "DiRT crashed inside Meta's 32-bit OpenXR runtime (Meta Horizon Link) as VR started, before DiRT 1 VR drew anything. "
                + "Choose SteamVR as the VR runtime: it runs the headset over Quest Link or Air Link too. " + note;
        return GpuStopped(Path.Combine(logFolder, "proxy.log")) switch
        {
            "hung" => "The graphics driver reset the GPU (it stopped responding: reason \"GPU hung\", not out of memory), and DiRT could not go on. "
                + "That happens when the card is at its limit for long, or overheats: try a lower VR resolution, antialiasing or VR quality, "
                + "check that the card is not overclocked, and update its driver. " + note,
            "removed" => "The graphics driver stopped the GPU first (device removed), and DiRT could not go on. That is most often the graphics card running out of "
                + "its own memory: try a lower VR quality, VR resolution or antialiasing. " + note,
            _ => note,
        };
    }

    // The renderer's "CRASH: unhandled exception ... (module+offset)" line names the module it crashed in.
    private static bool CrashedIn(string proxyLog, params string[] modules)
    {
        try
        {
            using var stream = new FileStream(proxyLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(stream).ReadToEnd().Split('\n').Any(line => line.Contains("CRASH: unhandled exception", StringComparison.Ordinal)
                && modules.Any(module => line.Contains("(" + module, StringComparison.OrdinalIgnoreCase)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    // The renderer logs "GPU stopped:" (or DXGI's 887a0005, device removed) when the driver took the GPU away.
    // "hung" when the driver's reason was 887a0006 (DXGI_ERROR_DEVICE_HUNG), "removed" for any other, else null.
    private static string? GpuStopped(string proxyLog)
    {
        try
        {
            using var stream = new FileStream(proxyLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var text = new StreamReader(stream).ReadToEnd();
            if (!text.Contains("GPU stopped:", StringComparison.Ordinal) && !text.Contains("failed (887a0005)", StringComparison.Ordinal)) return null;
            return text.Contains("(reason 887a0006", StringComparison.Ordinal) ? "hung" : "removed";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // The renderer logs "VR disabled: <why>" when OpenXR did not start; the game then ran on the
    // monitor only. Returns a sentence for the launcher, or null when VR started.
    private static string? VrProblem(string proxyLog, string runtime, IReadOnlyDictionary<string, string> environment)
    {
        string[] lines;
        try
        {
            using var stream = new FileStream(proxyLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            lines = reader.ReadToEnd().Split('\n');
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        if (!lines.Any(line => line.Contains("VR disabled:", StringComparison.Ordinal))) return null;
        static string Text(string line) => line.Length > 0 && line.IndexOf("] ", StringComparison.Ordinal) is var at and >= 0 ? line[(at + 2)..].Trim() : line.Trim();
        var used = lines.Where(line => line.Contains("] XR runtime ", StringComparison.Ordinal)).Select(Text).FirstOrDefault();
        var why = lines.Where(line => line.Contains("] XR", StringComparison.Ordinal) && !line.Contains("] XR runtime ", StringComparison.Ordinal))
            .Select(Text).LastOrDefault() ?? lines.Where(line => line.Contains("VR disabled:", StringComparison.Ordinal)).Select(Text).First();
        var hint = runtime == OpenXrRuntimes.Default
            ? " If your headset runs through SteamVR (Windows Mixed Reality, Index, Vive, Pimax) or Virtual Desktop, choose that VR runtime in the launcher."
            : " Check that the headset is connected and its PC software is running.";
        var layers = VrApiLayers.Installed32().Where(layer => !environment.ContainsKey(layer.DisableVariable)).Select(layer => layer.DisplayName).ToList();
        if (layers.Count > 0)
            hint += $" OpenXR add-ons loaded into DiRT: {string.Join(", ", layers)}; if VR still does not start, turn them off for DiRT under VR runtime.";
        return $"VR did not start, so DiRT ran on the monitor only ({used ?? "no OpenXR runtime"}: {why}).{hint}";
    }

    // The game can leave a second process behind for a moment while it shuts down.
    private static async Task WaitForGameToClose(string game)
    {
        for (var i = 0; i < 50 && GameInstall.IsRunning(game); ++i) await Task.Delay(200);
    }
}
