using System.Diagnostics;
using System.Security.Cryptography;

namespace DiRT1VR;

// A DiRT 1 folder: where DiRT.exe is, and whether it is a build the renderer knows.
internal static class GameInstall
{
    public const string ExeName = "DiRT.exe";

    // Must match src/game_build.h (kKnownBuilds). Other builds run without VR.
    public static readonly IReadOnlyDictionary<string, string> KnownBuilds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["e10268f8233b90a9c162e097ffa81b272d49824487ec80ca6d0ba6fd3cb4e3c3"] = "1.2.0.0 (patch 1.21)",
    };

    public static string ExePath(string folder) => Path.Combine(folder, ExeName);

    public static bool LooksLikeGame(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && File.Exists(ExePath(folder));

    // Folders worth trying when nothing was saved yet.
    public static IEnumerable<string> Candidates()
    {
        var programFiles = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        foreach (var root in programFiles.Where(r => r.Length > 0))
        {
            yield return Path.Combine(root, "Codemasters", "DiRT");
            yield return Path.Combine(root, "Codemasters", "Colin McRae DiRT");
        }
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "DiRT 1");
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "DiRT");
        }
    }

    public static string? Detect() => Candidates().FirstOrDefault(LooksLikeGame);

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    // The build's name, or null for one the renderer does not know.
    public static string? KnownBuild(string folder, out string hash)
    {
        hash = Sha256(ExePath(folder));
        return KnownBuilds.TryGetValue(hash, out var name) ? name : null;
    }

    public static bool IsRunning(string folder)
    {
        var exe = Path.GetFullPath(ExePath(folder));
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
        {
            using (process)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    return true; // cannot tell: assume it is ours
                }
            }
        }
        return false;
    }
}
