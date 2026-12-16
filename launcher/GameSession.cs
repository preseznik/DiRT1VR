using System.Diagnostics;
using System.Globalization;

namespace DiRT1VR;

internal sealed record SessionRequest(string Game, bool Vr, int EyePercent, int ScreenDistanceCm, int ScreenWidthCm);

// One play session: put the renderer into the game folder, start DiRT.exe with the renderer's
// settings in its environment, wait for it to close, and take the renderer out again.
internal static class GameSession
{
    public const string ProxyName = "d3d9.dll";

    public static string LogDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR", "logs");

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
        SessionJournal.Delete(game);
        return true;
    }

    public static async Task<int> RunAsync(SessionRequest request, IProgress<string> status)
    {
        var game = Path.GetFullPath(request.Game);
        if (!GameInstall.LooksLikeGame(game)) throw new IOException($"{GameInstall.ExeName} is not in {game}.");
        if (GameInstall.IsRunning(game)) throw new IOException("DiRT is already running from this folder.");
        var proxy = ProxySource() ?? throw new IOException(@"The renderer (renderer\d3d9.dll) is missing next to DiRT1VR.exe. Reinstall DiRT 1 VR.");

        var logFolder = Path.Combine(LogDirectory, $"{DateTime.Now:yyyyMMdd-HHmmss}-{(request.Vr ? "vr" : "flat")}");
        Directory.CreateDirectory(logFolder);
        using var log = new StreamWriter(Path.Combine(logFolder, "launcher.log")) { AutoFlush = true };
        void Note(string text) => log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");
        Note($"DiRT 1 VR {typeof(GameSession).Assembly.GetName().Version}, session for {game}, {(request.Vr ? "VR" : "desktop")}");

        if (Recover(game, out var leftovers))
        {
            Note("Restored the files of an earlier session first.");
            foreach (var line in leftovers) Note("  " + line);
        }
        var build = GameInstall.KnownBuild(game, out var hash);
        Note($"{GameInstall.ExeName} sha256 {hash}: {build ?? "unknown build"}");
        if (build is null && request.Vr)
            throw new IOException($"This {GameInstall.ExeName} is not a build DiRT 1 VR knows (it needs version 1.2.0.0, patch 1.21). Update the game, or play without VR.");

        var target = SessionJournal.CheckRelative(game, ProxyName);
        if (File.Exists(target))
            throw new IOException($"Another {ProxyName} is in the game folder ({target}), probably from another mod. Move it out of the folder, then launch again.");

        status.Report("Preparing the game folder…");
        var journal = new SessionJournal(game, DateTime.UtcNow, request.Vr, [new JournalFile(ProxyName, GameInstall.Sha256(proxy))]);
        journal.Save(); // before the file, so a crash in between is still undone
        File.Copy(proxy, target);
        Note($"Placed {ProxyName}.");

        try
        {
            var start = new ProcessStartInfo(GameInstall.ExePath(game)) { WorkingDirectory = game, UseShellExecute = false };
            start.Environment["DIRT1VR_ACTIVE"] = "1";
            start.Environment["DIRT1VR_LOG_DIR"] = logFolder;
            if (request.Vr)
            {
                start.Environment["DIRT1VR_VR"] = "1";
                start.Environment["DIRT1VR_D3D9ON12"] = "1";
                start.Environment["DIRT1VR_EYE_PERCENT"] = request.EyePercent.ToString(CultureInfo.InvariantCulture);
                start.Environment["DIRT1VR_SCREEN_CM"] = string.Create(CultureInfo.InvariantCulture, $"{request.ScreenDistanceCm},{request.ScreenWidthCm}");
            }
            status.Report("DiRT is running. Quit the game as usual to finish.");
            using var process = Process.Start(start) ?? throw new IOException("DiRT did not start.");
            Note($"Started DiRT.exe, process {process.Id}.");
            await process.WaitForExitAsync();
            Note($"DiRT exited with code {process.ExitCode}.");
            return process.ExitCode;
        }
        finally
        {
            status.Report("Restoring the original files…");
            await WaitForGameToClose(game);
            var kept = journal.Restore();
            foreach (var line in kept) Note(line);
            if (kept.Count == 0) SessionJournal.Delete(game);
            Note("Restored the original files.");
        }
    }

    // The game can leave a second process behind for a moment while it shuts down.
    private static async Task WaitForGameToClose(string game)
    {
        for (var i = 0; i < 50 && GameInstall.IsRunning(game); ++i) await Task.Delay(200);
    }
}
