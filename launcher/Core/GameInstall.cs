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
        ["e10268f8233b90a9c162e097ffa81b272d49824487ec80ca6d0ba6fd3cb4e3c3"] = "1.2.0.0 (patch 1.22)",
    };

    // The known builds with the Large Address Aware header bit set (a VR session sets it, Restore clears it).
    public static readonly IReadOnlyDictionary<string, string> LaaBuilds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["e4b66bd39e1a516674e885af7d459751bf87bd85e4f69c17e4ab65f67755aaed"] = "e10268f8233b90a9c162e097ffa81b272d49824487ec80ca6d0ba6fd3cb4e3c3",
    };

    // The hash of the known build's LAA variant, or null.
    public static string? LaaVariant(string originalHash) =>
        LaaBuilds.FirstOrDefault(pair => string.Equals(pair.Value, originalHash, StringComparison.OrdinalIgnoreCase)).Key;

    // Sets or clears the Large Address Aware bit of DiRT.exe. Only the known build and its LAA
    // variant are touched, and the result is checked by hash before it replaces the file.
    public static void SetLargeAddressAware(string folder, string originalHash, bool on)
    {
        var exe = ExePath(folder);
        var variant = LaaVariant(originalHash) ?? throw new IOException("Large Address Aware is only applied to the known build.");
        var bytes = File.ReadAllBytes(exe);
        var current = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var wanted = on ? variant : originalHash;
        if (string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase)) return;
        var from = on ? originalHash : variant;
        if (!string.Equals(current, from, StringComparison.OrdinalIgnoreCase))
            throw new IOException($"{ExeName} changed since the session started, so it was left as it is.");
        var characteristics = BitConverter.ToInt32(bytes, 0x3C) + 22;
        bytes[characteristics] = on ? (byte)(bytes[characteristics] | 0x20) : (byte)(bytes[characteristics] & ~0x20);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), wanted, StringComparison.OrdinalIgnoreCase))
            throw new IOException($"The Large Address Aware check of {ExeName} failed; the file was left as it is.");
        var attributes = File.GetAttributes(exe);
        var temporary = exe + ".dirt1vr.tmp";
        File.WriteAllBytes(temporary, bytes);
        if ((attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(exe, attributes & ~FileAttributes.ReadOnly);
        File.Move(temporary, exe, true);
        File.SetAttributes(exe, attributes);
    }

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
        foreach (var library in SteamLibrary.SteamLibraries())
            foreach (var name in new[] { "Colin McRae DiRT", "Colin McRae - DiRT", "DiRT", "DiRT 1" })
                yield return Path.Combine(library, "steamapps", "common", name);
        foreach (var installed in UninstallEntries()) yield return installed;
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "DiRT 1");
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "DiRT");
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "Colin McRae DiRT");
        }
    }

    // Install folders of the retail, Steam or other installs Windows knows about (Programs and Features):
    // a DiRT entry that is not DiRT 2/3/4, Rally or Showdown.
    private static IEnumerable<string> UninstallEntries()
    {
        var folders = new List<string>();
        foreach (var hive in new[] { Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryHive.CurrentUser })
            foreach (var view in new[] { Microsoft.Win32.RegistryView.Registry32, Microsoft.Win32.RegistryView.Registry64 })
            {
                try
                {
                    using var root = Microsoft.Win32.RegistryKey.OpenBaseKey(hive, view);
                    using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (uninstall is null) continue;
                    foreach (var name in uninstall.GetSubKeyNames())
                    {
                        using var entry = uninstall.OpenSubKey(name);
                        if (entry?.GetValue("DisplayName") is not string display || !IsDirtOne(display)) continue;
                        if (entry.GetValue("InstallLocation") is string location && location.Length > 0) folders.Add(location.Trim().Trim('"'));
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
        return folders;
    }

    internal static bool IsDirtOne(string name) =>
        name.Contains("DiRT", StringComparison.OrdinalIgnoreCase) &&
        !System.Text.RegularExpressions.Regex.IsMatch(name, @"DiRT\s*[2-5]|Rally|Showdown|VR", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    // Every game folder found, once each.
    public static List<string> DetectAll()
    {
        var found = new List<string>();
        foreach (var candidate in Candidates())
        {
            string full;
            try { full = Path.GetFullPath(candidate).TrimEnd('\\'); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
            if (LooksLikeGame(full) && !found.Contains(full, StringComparer.OrdinalIgnoreCase)) found.Add(full);
        }
        return found;
    }

    public static string? Detect() => DetectAll().FirstOrDefault();

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    // The build's name, or null for one the renderer does not know.
    public static string? KnownBuild(string folder, out string hash)
    {
        hash = Sha256(ExePath(folder));
        if (KnownBuilds.TryGetValue(hash, out var name)) return name;
        return LaaBuilds.TryGetValue(hash, out var original) && KnownBuilds.TryGetValue(original, out var laaName) ? laaName + ", Large Address Aware" : null;
    }

    // DiRT.exe's FileVersion as dotted numbers ("1.1.0.1"), or null when it has none.
    public static string? FileVersion(string folder)
    {
        var raw = FileVersionInfo.GetVersionInfo(ExePath(folder)).FileVersion;
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var parts = raw.Split([',', '.'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && parts.All(part => part.All(char.IsAsciiDigit)) ? string.Join('.', parts) : raw.Trim();
    }

    // DiRT.exe has StarForce's ".sforce3" sections (the disc release and patch 1.21; patch 1.22 removed them).
    public static bool HasStarForce(string folder)
    {
        try
        {
            var bytes = File.ReadAllBytes(ExePath(folder));
            if (bytes.Length < 0x40) return false;
            var pe = BitConverter.ToInt32(bytes, 0x3C);
            if (pe <= 0 || pe + 24 > bytes.Length) return false;
            int count = BitConverter.ToUInt16(bytes, pe + 6), optional = BitConverter.ToUInt16(bytes, pe + 20);
            var table = pe + 24 + optional;
            for (var i = 0; i < count && table + 40 * i + 8 <= bytes.Length; i++)
                if (System.Text.Encoding.ASCII.GetString(bytes, table + 40 * i, 8).TrimEnd('\0') == ".sforce3") return true;
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    public static string? TryFileVersion(string folder)
    {
        try { return FileVersion(folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // Why an unknown DiRT.exe gets no VR, and what to do about it. Release 1.0 and patch 1.1 builds
    // (FileVersion 1.0.x / 1.1.x, StarForce-protected or not) are older than the one the renderer
    // knows: Codemasters' patches bring them to 1.2.0.0. Patches 1.2 and 1.21 leave a 1.2.0.0 still wrapped in
    // StarForce (.sforce3 sections); patch 1.22, on top of it, gives the unprotected build VR knows.
    public static string UnknownBuildText(string folder)
    {
        var version = TryFileVersion(folder);
        var parsed = version is not null && Version.TryParse(version, out var v) ? v : null;
        if (parsed is not null && parsed < new Version(1, 2))
            return $"This DiRT.exe is version {version}, older than the one DiRT 1 VR needs (1.2.0.0, patch 1.22). " +
                   "Install Codemasters' DiRT patches 1.2, 1.21 and then 1.22 to play in VR. Launch works without VR.";
        if (parsed == new Version(1, 2, 0, 0) && HasStarForce(folder))
            return "This DiRT.exe is 1.2.0.0 with StarForce (patch 1.2 or 1.21). Install Codemasters' DiRT patches 1.21 and then 1.22 on top: " +
                   "it removes StarForce and gives the build DiRT 1 VR needs. Launch works without VR.";
        return $"This DiRT.exe{(version is null ? "" : $" (version {version})")} is not a build DiRT 1 VR knows. " +
               "It needs version 1.2.0.0 (patch 1.22), unmodified. Launch works without VR.";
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
