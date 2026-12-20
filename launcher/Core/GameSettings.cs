using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DiRT1VR;

internal sealed record GameResolution(int Width, int Height);

// The resolution in the game's hardwaresettings\hardware_settings_config.xml. In a VR session the
// renderer makes the game run at the headset's eye size, and the game may save that size to the
// file; the launcher notes the user's resolution before the session and puts it back afterwards,
// changing nothing else in the file.
// The game's UDP telemetry settings. Delay: frames between packets (1 every frame); ExtraData 0-3:
// how much each packet holds (3: the full 148-byte packet SimHub and most tools expect).
internal sealed record GameTelemetry(bool Enabled, string Ip, int Port, int Delay, int ExtraData)
{
    public bool Valid => System.Net.IPAddress.TryParse(Ip, out var address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                         Port is >= 1 and <= 65535 && Delay is >= 1 and <= 100 && ExtraData is >= 0 and <= 3;
}

internal static partial class GameSettings
{
    public const string Relative = @"hardwaresettings\hardware_settings_config.xml";

    [GeneratedRegex("<resolution\\s+width=\"(\\d+)\"\\s+height=\"(\\d+)\"")]
    private static partial Regex ResolutionPattern();

    public const string DefaultsRelative = @"system\hardware_settings_config.xml";

    // Puts the game's default hardware settings in place when it has none; the note for the log, or null.
    public static string? SeedFromDefaults(string game)
    {
        var path = SessionJournal.CheckRelative(game, Relative);
        var defaults = SessionJournal.CheckRelative(game, DefaultsRelative);
        if (File.Exists(path) || !File.Exists(defaults)) return null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(defaults, path);
            return $"The game had no {Relative} (its options were never saved): DiRT's defaults ({DefaultsRelative}) put in place, so the launcher's settings apply.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"The game has no {Relative}, and DiRT's defaults could not be put in place: {error.Message}";
        }
    }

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

    // The game's own UDP telemetry (Codemasters "motion" output, for motion rigs and dashboards such
    // as SimHub): <motion enabled ip port delay extradata />. The game has no menu for it.
    [GeneratedRegex("<motion\\s[^>]*/>")]
    private static partial Regex MotionPattern();

    private static string? Attribute(string element, string name) =>
        Regex.Match(element, $"\\s{name}=\"([^\"]*)\"") is { Success: true } match ? match.Groups[1].Value : null;

    public static GameTelemetry? ReadTelemetry(string game)
    {
        if (Load(game) is not { } file) return null;
        var matches = MotionPattern().Matches(file.Text);
        if (matches.Count != 1) return null;
        var element = matches[0].Value;
        static int Number(string? text, int fallback) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;
        return new GameTelemetry(Attribute(element, "enabled") == "true", Attribute(element, "ip") ?? "127.0.0.1",
            Number(Attribute(element, "port"), 20777), Number(Attribute(element, "delay"), 1), Number(Attribute(element, "extradata"), 0));
    }

    // Writes the <motion> element (only it); false when the file has no single one.
    public static bool WriteTelemetry(string game, GameTelemetry telemetry)
    {
        if (Load(game) is not { } file) return false;
        var matches = MotionPattern().Matches(file.Text);
        if (matches.Count != 1) return false;
        var element = string.Create(CultureInfo.InvariantCulture,
            $"<motion enabled=\"{(telemetry.Enabled ? "true" : "false")}\" ip=\"{telemetry.Ip}\" port=\"{telemetry.Port}\" delay=\"{telemetry.Delay}\" extradata=\"{telemetry.ExtraData}\" />");
        if (element == matches[0].Value) return true;
        var changed = file.Text[..matches[0].Index] + element + file.Text[(matches[0].Index + matches[0].Length)..];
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
