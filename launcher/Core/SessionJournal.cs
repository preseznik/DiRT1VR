using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DiRT1VR;

internal sealed record JournalFile(string Relative, string Sha256);
// A game file the session changed: its original bytes (base64) and the hash of what the session wrote.
internal sealed record ReplacedFile(string Relative, string Original, string WrittenSha256);

// What a session put into the game folder, written before the files themselves, so that a crash,
// a power cut or a killed launcher can always be undone with Restore original files.
// Same idea as rFactor1VR's SessionJournal: only files this session wrote, checked by hash, are removed.
// Resolution: the game's resolution setting before a VR session, put back afterwards (GameSettings).
// ActionMapPaths: ActionMap\actionMapPaths.xml as it was, while the session lists its driving controls maps.
// LaaOriginal: the hash of DiRT.exe before the session set its Large Address Aware bit (null: not set).
// Graphics: the game's graphics attributes ("element@attribute") before a VR quality preset was written.
internal sealed record SessionJournal(string Game, DateTime StartedUtc, bool Vr, List<JournalFile> Files, GameResolution? Resolution = null,
    string? LaaOriginal = null, Dictionary<string, int>? Multisampling = null, ReplacedFile? ActionMapPaths = null,
    Dictionary<string, string>? Graphics = null)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR", "sessions");

    public static string PathFor(string game)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(game).ToUpperInvariant())))[..16];
        return Path.Combine(Folder, key + ".json");
    }

    public static SessionJournal? Load(string game)
    {
        var path = PathFor(game);
        return File.Exists(path) ? JsonSerializer.Deserialize<SessionJournal>(File.ReadAllText(path)) : null;
    }

    public static void Delete(string game) => File.Delete(PathFor(game));

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var path = PathFor(Game);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Json));
        File.Move(temporary, path, true);
    }

    // A path inside the game folder (refuses anything that climbs out of it).
    public static string CheckRelative(string game, string relative)
    {
        var root = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException($"{relative} is outside the game folder.");
        return full;
    }

    // Removes the files this session wrote and puts the resolution back. Returns what was kept, and
    // why; what was put back is added to notes.
    public IReadOnlyList<string> Restore(List<string>? notes = null)
    {
        var kept = new List<string>();
        foreach (var file in Files)
        {
            var path = CheckRelative(Game, file.Relative);
            if (!File.Exists(path)) continue;
            if (!string.Equals(GameInstall.Sha256(path), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                kept.Add($"{file.Relative} changed since this session wrote it, so it was left in place.");
                continue;
            }
            File.Delete(path);
        }
        if (ActionMapPaths is not null)
        {
            try
            {
                var path = CheckRelative(Game, ActionMapPaths.Relative);
                if (File.Exists(path) && !string.Equals(GameInstall.Sha256(path), ActionMapPaths.WrittenSha256, StringComparison.OrdinalIgnoreCase))
                    kept.Add($"{ActionMapPaths.Relative} changed since this session wrote it, so it was left in place.");
                else
                {
                    File.WriteAllBytes(path, Convert.FromBase64String(ActionMapPaths.Original));
                    notes?.Add("Put the game's controller maps back.");
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                kept.Add($"Could not put {ActionMapPaths.Relative} back: {error.Message}");
            }
        }
        if (LaaOriginal is not null)
        {
            try
            {
                GameInstall.SetLargeAddressAware(Game, LaaOriginal, false);
                notes?.Add($"{GameInstall.ExeName}: Large Address Aware cleared again (the original file).");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                kept.Add($"Could not clear Large Address Aware of {GameInstall.ExeName}: {error.Message}");
            }
        }
        if (Multisampling is not null)
        {
            try
            {
                if (GameSettings.WriteMultisampling(Game, name => Multisampling.TryGetValue(name, out var level) ? level : 0))
                    notes?.Add("Put the game's antialiasing setting back.");
            }
            catch (IOException error)
            {
                kept.Add($"Could not put the game's antialiasing setting back: {error.Message}");
            }
        }
        if (Graphics is not null)
        {
            try
            {
                GraphicsQuality.Write(Game, Graphics);
                notes?.Add("Put the game's graphics settings back.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                kept.Add($"Could not put the game's graphics settings back: {error.Message}");
            }
        }
        if (Resolution is not null)
        {
            try
            {
                if (GameSettings.Restore(Game, Resolution) is { } note) notes?.Add(note);
            }
            catch (IOException error)
            {
                kept.Add($"Could not put the game's resolution back to {Resolution.Width}x{Resolution.Height}: {error.Message}");
            }
        }
        return kept;
    }
}
