using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DiRT1VR;

internal sealed record GameResolution(int Width, int Height);

// The resolution in the game's hardwaresettings\hardware_settings_config.xml. In a VR session the
// renderer makes the game run at the headset's eye size, and the game may save that size to the
// file; the launcher notes the user's resolution before the session and puts it back afterwards,
// changing nothing else in the file.
internal static partial class GameSettings
{
    public const string Relative = @"hardwaresettings\hardware_settings_config.xml";

    [GeneratedRegex("<resolution\\s+width=\"(\\d+)\"\\s+height=\"(\\d+)\"")]
    private static partial Regex ResolutionPattern();

    public static GameResolution? Read(string game)
    {
        var path = SessionJournal.CheckRelative(game, Relative);
        if (!File.Exists(path)) return null;
        var match = ResolutionPattern().Match(File.ReadAllText(path));
        if (!match.Success) return null;
        return new GameResolution(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                                  int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
    }

    // The game's antialiasing (MSAA): the level of <multisampling>, <back_buffer> and <colour_target>.
    [GeneratedRegex("<(multisampling|back_buffer|colour_target)\\s+level=\"(\\d+)\"")]
    private static partial Regex MultisamplingPattern();

    private static (string Text, UTF8Encoding Encoding, string Path)? Load(string game)
    {
        var path = SessionJournal.CheckRelative(game, Relative);
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        var encoding = new UTF8Encoding(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = encoding.GetString(bytes);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        return (text, encoding, path);
    }

    public static Dictionary<string, int>? ReadMultisampling(string game)
    {
        if (Load(game) is not { } file) return null;
        var levels = new Dictionary<string, int>();
        foreach (Match match in MultisamplingPattern().Matches(file.Text))
            levels.TryAdd(match.Groups[1].Value, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
        return levels.Count > 0 ? levels : null;
    }

    // Sets the levels (one for all, or each its own); false when the file has none.
    public static bool WriteMultisampling(string game, Func<string, int> level)
    {
        if (Load(game) is not { } file) return false;
        var changed = MultisamplingPattern().Replace(file.Text, match =>
            string.Create(CultureInfo.InvariantCulture, $"<{match.Groups[1].Value} level=\"{level(match.Groups[1].Value)}\""));
        if (changed == file.Text) return MultisamplingPattern().IsMatch(file.Text);
        var temporary = file.Path + ".dirt1vr-tmp";
        File.WriteAllText(temporary, changed, file.Encoding);
        File.Move(temporary, file.Path, true);
        return true;
    }

    // Puts the resolution back if the file now holds another. Returns a note of what was done, or null.
    public static string? Restore(string game, GameResolution original)
    {
        var path = SessionJournal.CheckRelative(game, Relative);
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        var encoding = new UTF8Encoding(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = encoding.GetString(bytes);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        var match = ResolutionPattern().Match(text);
        if (!match.Success) return null;
        var current = $"{match.Groups[1].Value}x{match.Groups[2].Value}";
        if (current == $"{original.Width}x{original.Height}") return null;
        var replaced = text[..match.Index] +
                       string.Create(CultureInfo.InvariantCulture, $"<resolution width=\"{original.Width}\" height=\"{original.Height}\"") +
                       text[(match.Index + match.Length)..];
        var temporary = path + ".dirt1vr-tmp";
        File.WriteAllText(temporary, replaced, encoding);
        File.Move(temporary, path, true);
        return $"Put the game's resolution back to {original.Width}x{original.Height} (the session left {current}).";
    }
}
