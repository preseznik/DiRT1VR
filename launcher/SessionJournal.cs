using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DiRT1VR;

internal sealed record JournalFile(string Relative, string Sha256);

// What a session put into the game folder, written before the files themselves, so that a crash,
// a power cut or a killed launcher can always be undone with Restore original files.
// Same idea as rFactor1VR's SessionJournal: only files this session wrote, checked by hash, are removed.
internal sealed record SessionJournal(string Game, DateTime StartedUtc, bool Vr, List<JournalFile> Files)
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

    // Removes the files this session wrote. Returns what was kept, and why.
    public IReadOnlyList<string> Restore()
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
        return kept;
    }
}
