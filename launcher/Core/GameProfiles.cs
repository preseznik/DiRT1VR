using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DiRT1VR;

// A game profile kept by the launcher: a DiRT save (one Autosave0 folder) with a name, in
// %LOCALAPPDATA%\DiRT1VR\game-profiles\<id>\ (profile.json, Autosave0\). DiRT itself has one save,
// savegame\Autosave0 in its folder; "Use" puts a profile's save there. A profile without a save is a
// new career: DiRT starts one when it finds no save.
internal sealed record GameProfile(string Id, string Name, DateTime Created, string Folder, SaveSummary? Save, string? Problem)
{
    public string SaveFolder => Path.Combine(Folder, GameProfiles.SaveName);
    public bool NewCareer => !Directory.Exists(SaveFolder);
}

// One change the launcher made to DiRT's save, so it can be undone: the save as it was, kept in
// backups\<stamp>\Autosave0 (or no folder when there was none), and which profile was in use.
internal sealed record SaveChange(string What, DateTime When, string Backup, string? ActiveBefore);

internal enum ProfileStart { CopyOfCurrent, EverythingUnlocked, NewCareer }

// Every write here: only when the player asks in the launcher, only while DiRT is closed, and the
// save DiRT has is copied to backups\ first (the newest 20 are kept); Undo puts it back.
internal static class GameProfiles
{
    public const string SaveName = "Autosave0";
    private const int BackupsKept = 20;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // DIRT1VR_GAME_PROFILES: another folder, for tests.
    public static string Root => Environment.GetEnvironmentVariable("DIRT1VR_GAME_PROFILES") is { Length: > 0 } other ? other
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR", "game-profiles");
    private static string Backups => Path.Combine(Root, "backups");
    private static string StatePath => Path.Combine(Root, "state.json");

    public static string LiveFolder(string game) => Path.Combine(game.Trim(), "savegame", SaveName);

    // The save DiRT has now; null when there is none (a new career starts), a problem when unreadable.
    public static SaveSummary? Live(string game, out string? problem)
    {
        problem = null;
        var folder = LiveFolder(game);
        if (!Directory.Exists(folder) || !File.Exists(Path.Combine(folder, SaveSummary.UnlockRecord))) return null;
        try { return SaveSummary.Read(folder); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            problem = "DiRT's save could not be read: " + error.Message;
            return null;
        }
    }

    public static List<GameProfile> List()
    {
        var list = new List<GameProfile>();
        if (!Directory.Exists(Root)) return list;
        foreach (var folder in Directory.GetDirectories(Root))
        {
            var info = Path.Combine(folder, "profile.json");
            if (!File.Exists(info)) continue;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(info));
                var name = document.RootElement.GetProperty("name").GetString() ?? Path.GetFileName(folder);
                var created = document.RootElement.TryGetProperty("created", out var c) && c.TryGetDateTime(out var t) ? t : Directory.GetCreationTime(folder);
                SaveSummary? save = null;
                string? problem = null;
                var saveFolder = Path.Combine(folder, SaveName);
                if (Directory.Exists(saveFolder))
                {
                    try { save = SaveSummary.Read(saveFolder); }
                    catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { problem = error.Message; }
                }
                list.Add(new(Path.GetFileName(folder), name, created, folder, save, problem));
            }
            catch (Exception error) when (error is IOException or JsonException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException) { }
        }
        return list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // The profile whose save DiRT has now (the last one used here), if any.
    public static string? ActiveId => ReadState().Active;
    public static SaveChange? LastChange => ReadState().Last;

    public static bool GameRunning(string game)
    {
        var exe = Path.GetFullPath(Path.Combine(game.Trim(), "DiRT.exe"));
        foreach (var process in Process.GetProcessesByName("DiRT"))
        {
            using (process)
            {
                try { if (string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return true; }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return true; }
            }
        }
        return false;
    }

    // A new profile. Its save: a copy of DiRT's save (optionally with every unlock granted), or none.
    public static GameProfile Create(string game, string name, ProfileStart start)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Give the profile a name.");
        var live = LiveFolder(game);
        if (start != ProfileStart.NewCareer && !File.Exists(Path.Combine(live, SaveSummary.UnlockRecord)))
            throw new InvalidOperationException("DiRT has no save to copy yet: start DiRT once (or pick New career).");
        if (start != ProfileStart.NewCareer && GameRunning(game))
            throw new InvalidOperationException("Close DiRT first: it may be writing its save.");
        var id = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..6];
        var folder = Path.Combine(Root, id);
        var staged = folder + ".new";
        Directory.CreateDirectory(staged);
        try
        {
            if (start != ProfileStart.NewCareer)
            {
                CopyFolder(live, Path.Combine(staged, SaveName));
                if (start == ProfileStart.EverythingUnlocked) SaveSummary.UnlockAll(Path.Combine(staged, SaveName));
                SaveSummary.Read(Path.Combine(staged, SaveName));
            }
            File.WriteAllText(Path.Combine(staged, "profile.json"), JsonSerializer.Serialize(new { name, created = DateTime.Now, start = start.ToString() }, Json));
            Directory.Move(staged, folder);
        }
        catch
        {
            TryDelete(staged);
            throw;
        }
        return List().First(p => p.Id == id);
    }

    // Puts a profile's save in DiRT's folder. DiRT's save goes back into the profile it came from
    // (it has that profile's progress), or, when it came from none, it is kept as a new profile;
    // either way a backup is made first, for Undo.
    public static string Use(string game, GameProfile profile)
    {
        RequireClosed(game);
        if (profile.Problem is not null) throw new InvalidOperationException($"\"{profile.Name}\" has a save that cannot be read: {profile.Problem}");
        var state = ReadState();
        var live = LiveFolder(game);
        if (state.Active == profile.Id && Directory.Exists(live) == !profile.NewCareer) return $"DiRT already has \"{profile.Name}\".";
        var backup = Backup(live);
        var keptAs = "";
        if (Directory.Exists(live))
        {
            var from = state.Active is { } active ? List().FirstOrDefault(p => p.Id == active) : null;
            if (from is not null && from.Id != profile.Id)
            {
                ReplaceFolder(live, from.SaveFolder);
                keptAs = $" Your progress went back into \"{from.Name}\".";
            }
            else if (from is null)
            {
                var summary = Live(game, out _);
                var kept = Create(game, summary is null ? "My save" : $"{(summary.Player.Length > 0 ? summary.Player : "My save")} ({DateTime.Now:d MMM yyyy})", ProfileStart.CopyOfCurrent);
                keptAs = $" Your save was kept as \"{kept.Name}\".";
            }
        }
        if (profile.NewCareer) RemoveFolder(live);
        else ReplaceFolder(profile.SaveFolder, live);
        WriteState(new(profile.Id, new($"Use \"{profile.Name}\"", DateTime.Now, backup, state.Active)));
        return (profile.NewCareer ? $"DiRT starts a new career next time (\"{profile.Name}\")." : $"DiRT now has \"{profile.Name}\".") + keptAs;
    }

    // Puts DiRT's save back as it was before the last change (and that change's save is backed up too).
    public static string Undo(string game)
    {
        RequireClosed(game);
        var state = ReadState();
        if (state.Last is not { } last) throw new InvalidOperationException("There is nothing to undo.");
        if (!Directory.Exists(last.Backup)) throw new InvalidOperationException("The backup of that change is gone.");
        var live = LiveFolder(game);
        var backup = Backup(live);
        var saved = Path.Combine(last.Backup, SaveName);
        if (Directory.Exists(saved)) ReplaceFolder(saved, live);
        else RemoveFolder(live);
        WriteState(new(last.ActiveBefore, new($"Undo \"{last.What}\"", DateTime.Now, backup, state.Active)));
        return $"Undone: {last.What} ({last.When:t}). DiRT has the save it had before.";
    }

    // A profile to the Recycle Bin (it can be restored from there).
    public static void Delete(GameProfile profile)
    {
        if (!Directory.Exists(profile.Folder)) return;
        if (!Recycle(profile.Folder)) throw new IOException("The profile could not be moved to the Recycle Bin.");
        var state = ReadState();
        if (state.Active == profile.Id) WriteState(state with { Active = null });
    }

    public static void Rename(GameProfile profile, string name)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Give the profile a name.");
        var info = Path.Combine(profile.Folder, "profile.json");
        File.WriteAllText(info + ".new", JsonSerializer.Serialize(new { name, created = profile.Created }, Json));
        File.Move(info + ".new", info, true);
    }

    private static void RequireClosed(string game)
    {
        if (!Directory.Exists(Path.Combine(game.Trim(), "savegame")) && !File.Exists(Path.Combine(game.Trim(), "DiRT.exe")))
            throw new InvalidOperationException("Choose the DiRT folder first.");
        if (GameRunning(game)) throw new InvalidOperationException("Close DiRT first: it keeps its save open while it runs.");
    }

    // Copies DiRT's save (if any) to backups\<stamp>\Autosave0; old backups beyond 20 go.
    private static string Backup(string live)
    {
        var folder = Path.Combine(Backups, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        if (Directory.Exists(live)) CopyFolder(live, Path.Combine(folder, SaveName));
        foreach (var old in Directory.GetDirectories(Backups).OrderByDescending(d => d, StringComparer.Ordinal).Skip(BackupsKept))
            TryDelete(old);
        return folder;
    }

    // target becomes a copy of source: copied beside it first, then swapped in by renames.
    private static void ReplaceFolder(string source, string target)
    {
        var staged = target + ".dirt1vr-new";
        var old = target + ".dirt1vr-old";
        TryDelete(staged);
        TryDelete(old);
        CopyFolder(source, staged);
        if (Directory.Exists(target)) Directory.Move(target, old);
        try { Directory.Move(staged, target); }
        catch
        {
            if (Directory.Exists(old) && !Directory.Exists(target)) Directory.Move(old, target);
            throw;
        }
        TryDelete(old);
    }

    private static void RemoveFolder(string target)
    {
        if (!Directory.Exists(target)) return;
        var old = target + ".dirt1vr-old";
        TryDelete(old);
        Directory.Move(target, old);
        TryDelete(old);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        foreach (var folder in Directory.GetDirectories(source)) CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
    }

    private static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private sealed record State(string? Active, SaveChange? Last);

    private static State ReadState()
    {
        try
        {
            if (!File.Exists(StatePath)) return new(null, null);
            return JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath)) ?? new(null, null);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return new(null, null); }
    }

    private static void WriteState(State state)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(StatePath + ".new", JsonSerializer.Serialize(state, Json));
        File.Move(StatePath + ".new", StatePath, true);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public IntPtr Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public IntPtr NameMappings;
        public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref FileOperation operation);

    private static bool Recycle(string path)
    {
        // FO_DELETE with FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI.
        var operation = new FileOperation { Function = 3, From = path + "\0\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 };
        return SHFileOperationW(ref operation) == 0 && !operation.Aborted && !Directory.Exists(path);
    }
}
