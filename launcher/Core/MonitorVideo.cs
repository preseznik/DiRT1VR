using System.Globalization;
using System.Runtime.InteropServices;

namespace DiRT1VR;

// Monitor video (Launch, not VR): the resolution, refresh rate, fullscreen or window, vsync,
// antialiasing and graphics quality DiRT runs with on the monitor. Each is "the game's setting"
// unless chosen. The launcher writes the chosen ones into DiRT's own hardwaresettings\
// hardware_settings_config.xml just before a monitor Launch, so they stay as if chosen in the game's
// options (a VR session changes the file for itself and puts it back afterwards, these included).
internal sealed record MonitorVideoChoice(string Resolution, int Refresh, string Display, string Vsync, int Msaa, string Quality)
{
    public static MonitorVideoChoice From(LauncherSettings s) =>
        new(s.MonitorResolution ?? "", s.MonitorRefresh, s.MonitorDisplay ?? "", s.MonitorVsync ?? "", s.MonitorMsaa, s.MonitorQuality ?? "");

    public bool Any => Resolution.Length > 0 || Refresh > 0 || Display.Length > 0 || Vsync.Length > 0 || Msaa >= 0 || Quality.Length > 0;
}

internal static class MonitorVideo
{
    // DiRT's own graphics presets (system\hardware_settings_options.xml graphicsDetail), with their labels.
    public static readonly (string Id, string Label)[] Qualities = [("", "The game's setting"), ("low", "Low"), ("medium", "Medium"), ("high", "High"), ("ultra", "Ultra")];
    public static readonly (string Id, string Label)[] Displays = [("", "The game's setting"), ("fullscreen", "Fullscreen"), ("window", "Window")];
    public static readonly (string Id, string Label)[] Vsyncs = [("", "The game's setting"), ("on", "On"), ("off", "Off")];
    public static readonly (int Level, string Label)[] MsaaLevels = [(-1, "The game's setting"), (0, "Off"), (2, "2x"), (4, "4x")];

    public sealed record Mode(int Width, int Height)
    {
        public string Id => string.Create(CultureInfo.InvariantCulture, $"{Width}x{Height}");
    }

    public static (int Width, int Height)? ParseResolution(string id)
    {
        var parts = id.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var w) &&
               int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var h) && w is >= 640 and <= 16384 && h is >= 480 and <= 16384
            ? (w, h) : null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int PositionX, PositionY;
        public uint DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public ushort LogPixels;
        public uint BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? device, int mode, ref DevMode devMode);

    // The main monitor's modes (32-bit colour, at least 800x600): sizes from the largest, and for each
    // its refresh rates from the highest.
    public static List<(Mode Size, List<int> Rates)> Modes()
    {
        var found = new Dictionary<Mode, SortedSet<int>>();
        var mode = new DevMode { Size = (ushort)Marshal.SizeOf<DevMode>() };
        for (var i = 0; i < 2000 && EnumDisplaySettingsW(null, i, ref mode); ++i)
        {
            if (mode.BitsPerPel != 32 || mode.PelsWidth < 800 || mode.PelsHeight < 600 || mode.DisplayFrequency < 24) continue;
            var size = new Mode((int)mode.PelsWidth, (int)mode.PelsHeight);
            if (!found.TryGetValue(size, out var rates)) found[size] = rates = [];
            rates.Add((int)mode.DisplayFrequency);
        }
        return found.OrderByDescending(m => m.Key.Width * m.Key.Height).ThenByDescending(m => m.Key.Width)
                    .Select(m => (m.Key, m.Value.Reverse().ToList())).ToList();
    }

    // DiRT's aspect for a size (its options: 4:3, 5:4, 16:9, 16:10; "normal" otherwise).
    public static string Aspect(int width, int height)
    {
        var ratio = (double)width / height;
        foreach (var (name, value) in new[] { ("16:9", 16.0 / 9), ("16:10", 16.0 / 10), ("4:3", 4.0 / 3), ("5:4", 5.0 / 4) })
            if (Math.Abs(ratio - value) < 0.02) return name;
        return "normal";
    }

    // What the choice writes ("element@attribute" -> value), and lines for the log.
    public static Dictionary<string, string> Values(string game, MonitorVideoChoice choice, List<string> notes)
    {
        var values = new Dictionary<string, string>();
        if (choice.Quality.Length > 0)
        {
            var preset = new GraphicsQuality.Preset(choice.Quality, choice.Quality, choice.Quality, new Dictionary<string, string>());
            foreach (var (key, value) in GraphicsQuality.Values(GraphicsQuality.Read(game), preset)) values[key] = value;
            values["graphics_detail@level"] = choice.Quality;
            notes.Add($"Graphics quality {Qualities.First(q => q.Id == choice.Quality).Label}.");
        }
        if (ParseResolution(choice.Resolution) is { } size)
        {
            values["resolution@width"] = size.Width.ToString(CultureInfo.InvariantCulture);
            values["resolution@height"] = size.Height.ToString(CultureInfo.InvariantCulture);
            values["resolution@aspect"] = Aspect(size.Width, size.Height);
            notes.Add($"Resolution {size.Width}x{size.Height}.");
        }
        if (choice.Refresh is >= 24 and <= 1000)
        {
            values["refreshRate@rate"] = choice.Refresh.ToString(CultureInfo.InvariantCulture);
            notes.Add($"Refresh rate {choice.Refresh} Hz.");
        }
        if (choice.Display is "fullscreen" or "window")
        {
            values["resolution@fullscreen"] = choice.Display == "fullscreen" ? "true" : "false";
            notes.Add(choice.Display == "fullscreen" ? "Fullscreen." : "In a window.");
        }
        if (choice.Vsync is "on" or "off")
        {
            values["resolution@vsync"] = choice.Vsync == "on" ? "1" : "0";
            notes.Add(choice.Vsync == "on" ? "Vsync on." : "Vsync off.");
        }
        return values;
    }

    // <resolution ...> (it holds <refreshRate />) and <refreshRate ... />: the opening tags' attributes.
    private static readonly System.Text.RegularExpressions.Regex ResolutionTag = new("<resolution\\s[^<>]*?/?>");
    private static readonly System.Text.RegularExpressions.Regex RefreshTag = new("<refreshRate\\s[^<>]*/>");

    private static string SetAttribute(string tag, string attribute, string value)
    {
        var pattern = new System.Text.RegularExpressions.Regex($"(\\s{attribute}=\")[^\"]*(\")");
        if (pattern.IsMatch(tag)) return pattern.Replace(tag, m => m.Groups[1].Value + value + m.Groups[2].Value, 1);
        var end = tag.EndsWith("/>", StringComparison.Ordinal) ? tag.Length - 2 : tag.Length - 1;
        return tag[..end].TrimEnd() + $" {attribute}=\"{value}\"" + tag[end..];
    }

    private static void WriteDisplay(string game, IReadOnlyDictionary<string, string> values)
    {
        if (values.Count == 0) return;
        var path = SessionJournal.CheckRelative(game, GameSettings.Relative);
        var bytes = File.ReadAllBytes(path);
        var encoding = new System.Text.UTF8Encoding(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = encoding.GetString(bytes);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        var changed = text;
        foreach (var (tagPattern, element) in new[] { (ResolutionTag, "resolution"), (RefreshTag, "refreshRate") })
        {
            var mine = values.Where(v => v.Key.StartsWith(element + "@", StringComparison.Ordinal)).ToList();
            if (mine.Count == 0) continue;
            var matches = tagPattern.Matches(changed);
            if (matches.Count != 1) throw new IOException($"The game's settings file has no single <{element}>.");
            var tag = matches[0].Value;
            foreach (var (key, value) in mine) tag = SetAttribute(tag, key.Split('@')[1], value);
            changed = changed[..matches[0].Index] + tag + changed[(matches[0].Index + matches[0].Length)..];
        }
        if (changed == text) return;
        var temporary = path + ".dirt1vr-tmp";
        File.WriteAllText(temporary, changed, encoding);
        File.Move(temporary, path, true);
    }

    // Before a monitor Launch: writes the chosen settings into DiRT's settings file. Returns the log lines.
    public static List<string> Apply(string game, MonitorVideoChoice choice)
    {
        var notes = new List<string>();
        if (!choice.Any) return notes;
        var values = Values(game, choice, notes);
        bool Display(string key) => key.StartsWith("resolution@", StringComparison.Ordinal) || key.StartsWith("refreshRate@", StringComparison.Ordinal);
        var preset = values.Where(v => !Display(v.Key)).ToDictionary(v => v.Key, v => v.Value);
        if (preset.Count > 0) GraphicsQuality.Write(game, preset);
        WriteDisplay(game, values.Where(v => Display(v.Key)).ToDictionary(v => v.Key, v => v.Value));
        if (choice.Msaa >= 0)
        {
            var level = choice.Msaa is 2 or 4 ? choice.Msaa : 0;
            if (GameSettings.WriteMultisampling(game, name => name is "multisampling" or "back_buffer" or "colour_target" ? level : 0))
                notes.Add(level > 1 ? $"Antialiasing {level}x." : "Antialiasing off.");
        }
        return notes;
    }
}
