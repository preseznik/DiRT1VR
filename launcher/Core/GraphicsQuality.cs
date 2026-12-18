using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DiRT1VR;

// VR graphics quality presets (DIRT3VR's GraphicsQuality, for DiRT 1). The values come from the
// game's own system\hardware_settings_options.xml: its graphicsDetail presets (low, medium, high,
// ultra) name an option of each category (shadows, particles, crowd, ...), and each option is the
// attributes it writes into hardwaresettings\hardware_settings_config.xml. A VR session writes the
// chosen preset's attributes for the session only (the journal keeps the originals and puts them
// back afterwards, as the antialiasing). Antialiasing, vsync, the resolution and the sound have
// their own settings and are not part of a preset. Every VR preset turns motion blur off.
internal static partial class GraphicsQuality
{
    public const string OptionsRelative = @"system\hardware_settings_options.xml";

    // Id, label, the game's preset it starts from, and the categories changed from it.
    public sealed record Preset(string Id, string Label, string Base, IReadOnlyDictionary<string, string> Changes);

    private static readonly Dictionary<string, string> NoBlur = new() { ["motionBlur"] = "off" };
    public static readonly IReadOnlyList<Preset> Presets =
    [
        new("vrultra", "VR Ultra", "ultra", NoBlur),
        new("vrhigh", "VR High", "high", NoBlur),
        new("vrbalanced", "VR Balanced", "high", new Dictionary<string, string> { ["motionBlur"] = "off", ["crowd"] = "medium", ["particles"] = "medium", ["shadows"] = "medium" }),
        new("vrmedium", "VR Medium", "medium", NoBlur),
        new("vrlow", "VR Low", "low", NoBlur),
        new("potato", "Potato / Low-End", "low", new Dictionary<string, string>
        {
            ["motionBlur"] = "off", ["crowd"] = "off", ["groundCover"] = "off", ["mirrors"] = "off", ["wind"] = "off", ["skidmarks"] = "off",
            ["reflections"] = "low", ["trees"] = "low", ["particles"] = "low", ["shadows"] = "low", ["vehicleDrivers"] = "low",
        }),
    ];

    // The order from the heaviest to the lightest, for Recommend.
    public static int Rank(string id) => Presets.ToList().FindIndex(p => p.Id == id);
    public static Preset? Find(string? id) => Presets.FirstOrDefault(p => p.Id == id);

    // The categories a preset sets (the rest of the game's preset is left out on purpose).
    private static readonly HashSet<string> Categories =
        ["wind", "shadows", "particles", "mirrors", "crowd", "groundCover", "trees", "reflections", "motionBlur", "skidmarks", "vehicleDrivers", "vehicleLOD"];

    // "element@attribute" -> value for each category option, and each game preset's options.
    public sealed record Catalog(Dictionary<string, Dictionary<string, Dictionary<string, string>>> Options, Dictionary<string, Dictionary<string, string>> GamePresets);

    public static Catalog Read(string game)
    {
        var path = SessionJournal.CheckRelative(game, OptionsRelative);
        var root = XDocument.Load(path).Root ?? throw new IOException($"{OptionsRelative} is empty.");
        var options = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>();
        var presets = new Dictionary<string, Dictionary<string, string>>();
        foreach (var category in root.Elements("category"))
        {
            var name = (string?)category.Attribute("name") ?? "";
            if (name == "graphicsDetail")
            {
                foreach (var option in category.Elements("option"))
                    presets[(string?)option.Attribute("name") ?? ""] = option.Elements("ref")
                        .Where(r => Categories.Contains((string?)r.Attribute("category") ?? ""))
                        .ToDictionary(r => (string)r.Attribute("category")!, r => (string?)r.Attribute("option") ?? "");
                continue;
            }
            if (!Categories.Contains(name)) continue;
            var choices = new Dictionary<string, Dictionary<string, string>>();
            foreach (var option in category.Elements("option"))
            {
                var written = new Dictionary<string, string>();
                foreach (var element in option.Elements())
                    foreach (var attribute in element.Attributes())
                        written[element.Name.LocalName + "@" + attribute.Name.LocalName] = attribute.Value;
                choices[(string?)option.Attribute("name") ?? ""] = written;
            }
            options[name] = choices;
        }
        return new Catalog(options, presets);
    }

    // The attributes a preset writes ("element@attribute" -> value).
    public static Dictionary<string, string> Values(Catalog catalog, Preset preset)
    {
        if (!catalog.GamePresets.TryGetValue(preset.Base, out var basis)) throw new IOException($"The game has no \"{preset.Base}\" graphics preset.");
        var chosen = new Dictionary<string, string>(basis);
        foreach (var (category, option) in preset.Changes) chosen[category] = option;
        var values = new Dictionary<string, string>();
        foreach (var (category, option) in chosen)
        {
            if (!catalog.Options.TryGetValue(category, out var choices) || !choices.TryGetValue(option, out var written))
                throw new IOException($"The game's graphics options have no {category} \"{option}\".");
            foreach (var (key, value) in written) values[key] = value;
        }
        return values;
    }

    // One line per category, for the launcher's note under the picker.
    public static string Describe(Preset preset) => preset.Id switch
    {
        "vrultra" => "DiRT's Ultra without motion blur.",
        "vrhigh" => "DiRT's High without motion blur.",
        "vrbalanced" => "DiRT's High with medium crowd, particles and shadows, without motion blur: High's look for less.",
        "vrmedium" => "DiRT's Medium (the game's default) without motion blur.",
        "vrlow" => "DiRT's Low without motion blur.",
        _ => "The lightest: DiRT's Low without crowd, ground cover, mirrors, wind, skid marks and motion blur.",
    };

    // ---- the game's settings file

    [GeneratedRegex("<([A-Za-z_]+)\\s[^<>]*/>")]
    private static partial Regex ElementPattern();

    private static Match? Single(string text, string element)
    {
        Match? found = null;
        foreach (Match match in ElementPattern().Matches(text))
        {
            if (match.Groups[1].Value != element) continue;
            if (found is not null) return null;
            found = match;
        }
        return found;
    }

    private static string? Get(string element, string attribute) =>
        Regex.Match(element, $"\\s{attribute}=\"([^\"]*)\"") is { Success: true } match ? match.Groups[1].Value : null;

    private static string Set(string element, string attribute, string value)
    {
        var pattern = new Regex($"(\\s{attribute}=\")[^\"]*(\")");
        if (pattern.IsMatch(element)) return pattern.Replace(element, m => m.Groups[1].Value + value + m.Groups[2].Value, 1);
        var end = element.LastIndexOf("/>", StringComparison.Ordinal);
        return element[..end].TrimEnd() + $" {attribute}=\"{value}\" />";
    }

    private static (string Text, UTF8Encoding Encoding, string Path) Load(string game)
    {
        var path = SessionJournal.CheckRelative(game, GameSettings.Relative);
        var bytes = File.ReadAllBytes(path);
        var encoding = new UTF8Encoding(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = encoding.GetString(bytes);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        return (text, encoding, path);
    }

    // The current values of these attributes ("" for one the file doesn't have); null when an element
    // is missing or there twice.
    public static Dictionary<string, string>? ReadCurrent(string game, IEnumerable<string> keys)
    {
        var (text, _, _) = Load(game);
        var result = new Dictionary<string, string>();
        foreach (var key in keys)
        {
            var parts = key.Split('@');
            if (Single(text, parts[0]) is not { } match) return null;
            result[key] = Get(match.Value, parts[1]) ?? "";
        }
        return result;
    }

    // Writes these attributes (an empty value leaves the attribute as it is); the rest of the file is kept.
    public static void Write(string game, IReadOnlyDictionary<string, string> values)
    {
        var (text, encoding, path) = Load(game);
        var changed = text;
        foreach (var group in values.Where(v => v.Value.Length > 0).GroupBy(v => v.Key.Split('@')[0]))
        {
            if (Single(changed, group.Key) is not { } match) throw new IOException($"The game's settings file has no single <{group.Key}>.");
            var element = match.Value;
            foreach (var (key, value) in group) element = Set(element, key.Split('@')[1], value);
            changed = changed[..match.Index] + element + changed[(match.Index + match.Length)..];
        }
        if (changed == text) return;
        var temporary = path + ".dirt1vr-tmp";
        File.WriteAllText(temporary, changed, encoding);
        File.Move(temporary, path, true);
    }

    // What a VR session's quality is, for matching a measured session to the settings now.
    public static string Key(LauncherSettings s) =>
        string.Create(CultureInfo.InvariantCulture, $"{(Find(s.VrQuality)?.Id ?? "game")}|{s.EyePercent}|{s.FovPercent}|{s.Msaa}");
}

// The renderer's performance-summary.json of a VR session (perf_summary.cpp; DIRT3VR's
// MeasuredPerformance), and the session it is in.
internal sealed class LastVrSession
{
    public DateTime Started { get; init; }
    public double TargetFps { get; init; }
    public double FpsMedian { get; init; }
    public double FpsLow { get; init; }
    public int Seconds { get; init; }
    public double? GpuPercent { get; init; }
    public double BlockedMs { get; init; }
    public string Limit { get; init; } = "insufficient";
    public double DipShare { get; init; }
    public string DipLimit { get; init; } = "none";
    public int EyeWidth { get; init; }
    public int EyeHeight { get; init; }
    public int Scale { get; init; }
    public string Adapter { get; init; } = "";
    public string Quality { get; init; } = "";

    public bool Usable => Seconds >= 10 && TargetFps > 0 && FpsMedian > 0 && Limit is "at_target" or "gpu" or "cpu" or "mixed";
    public bool Dips => DipShare >= 0.05;

    public static LastVrSession? Load()
    {
        try
        {
            if (!Directory.Exists(GameSession.LogDirectory)) return null;
            foreach (var folder in Directory.EnumerateDirectories(GameSession.LogDirectory, "*-vr").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Take(50))
            {
                var file = Path.Combine(folder, "performance-summary.json");
                if (!File.Exists(file) || new FileInfo(file).Length > 64 * 1024) continue;
                var started = DateTime.TryParseExact(Path.GetFileName(folder)[..15], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : File.GetCreationTime(file);
                return Parse(File.ReadAllText(file), started);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return null;
    }

    public static LastVrSession? Parse(string json, DateTime started)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (Number(root, "schema") != 1) return null;
            static JsonElement Child(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var c) ? c : default;
            static double? Number(JsonElement e, string key) =>
                e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;
            static string Text(JsonElement e, string key) =>
                e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var fps = Child(root, "fps");
            var headset = Child(root, "headset");
            var dips = Child(root, "dips");
            return new LastVrSession
            {
                Started = started, TargetFps = Number(root, "targetFps") ?? 0, FpsMedian = Number(fps, "p50") ?? 0, FpsLow = Number(fps, "p5") ?? 0,
                Seconds = (int)Math.Clamp(Number(fps, "windows") ?? 0, 0, int.MaxValue), GpuPercent = Number(Child(root, "gpuPercent"), "p50"),
                BlockedMs = Number(Child(root, "blockedMs"), "p50") ?? 0, Limit = Text(root, "limit"), DipShare = Number(dips, "share") ?? 0,
                DipLimit = Text(dips, "limit"), EyeWidth = (int)(Number(headset, "width") ?? 0), EyeHeight = (int)(Number(headset, "height") ?? 0),
                Scale = (int)(Number(headset, "scale") ?? 0), Adapter = Text(Child(root, "adapter"), "name").Trim(), Quality = Text(root, "quality"),
            };
        }
        catch (JsonException) { return null; }
    }

    // "Last VR session (18 Dec 10:32): 72 FPS median, 61 low (headset 90 Hz) · GPU 97% · limited by the GPU · 2064 × 2208 per eye at 100% · NVIDIA GeForce RTX 4080 SUPER."
    public string Describe()
    {
        var c = CultureInfo.CurrentCulture;
        var head = $"Last VR session ({Started.ToString("d MMM HH:mm", c)}): ";
        if (!Usable) return head + $"too short to measure ({Seconds} s in the race; at least 10 s of driving are needed).";
        var gpu = GpuPercent is { } g ? $"GPU {g.ToString("0", c)}%" : "GPU load unknown";
        var limited = Limit switch
        {
            "at_target" => Dips ? $"mostly holding the headset rate, dips in {(DipShare * 100).ToString("0", c)}% of seconds" + (DipLimit is "gpu" or "cpu" ? $" ({DipLimit.ToUpperInvariant()}-limited)" : "")
                                : "holding the headset rate",
            "gpu" => "limited by the GPU",
            "cpu" => "limited by the CPU (the GPU had room)",
            _ => "below the headset rate",
        };
        return head + $"{FpsMedian.ToString("0", c)} FPS median, {FpsLow.ToString("0", c)} low (headset {TargetFps.ToString("0", c)} Hz) · {gpu} · {limited} · " +
               $"{EyeWidth} × {EyeHeight} per eye at {Scale}%" + (Adapter.Length > 0 ? $" · {Adapter}" : "") + ".";
    }
}

// "Recommend for this PC" (DIRT3VR's GraphicsRecommendation): a VR resolution and a VR preset from the
// last VR session's measured frame rate. Only when that session ran the settings the launcher holds
// now; a starting point the launcher applies with Undo, never a silent change.
internal sealed record Recommendation(bool Changes, string Preset, int EyePercent, string Reason)
{
    private static int RoundFive(double value) => (int)Math.Round(value / 5, MidpointRounding.AwayFromZero) * 5;

    public static Recommendation For(LastVrSession? last, LauncherSettings now)
    {
        const string after = "Launch VR and drive for at least 10 seconds, then press Recommend again: it tunes from that session's measured frame rate.";
        var preset = GraphicsQuality.Find(now.VrQuality)?.Id ?? "";
        var eye = now.EyePercent;
        Recommendation Keep(string reason) => new(false, preset, eye, reason);
        if (last is null) return Keep("No measured VR session yet. " + after);
        if (!last.Usable) return Keep("The last VR session was too short to measure. " + after);
        if (last.Quality != GraphicsQuality.Key(now))
            return Keep("The last VR session used other VR settings (quality, resolution, field of view or antialiasing), so its frame rate doesn't tell how these would run. " + after);
        var c = CultureInfo.CurrentCulture;
        var rate = $"{last.FpsMedian.ToString("0", c)} of {last.TargetFps.ToString("0", c)} FPS";
        var gpu = last.GpuPercent is { } g ? $"{g.ToString("0", c)}%" : "an unknown load";
        int Clamp(int value) => Math.Clamp(value, 50, 150);
        // One preset lighter (the game's own settings count as VR Medium, DiRT's default).
        string Lighter()
        {
            var rank = GraphicsQuality.Rank(preset.Length > 0 ? preset : "vrmedium");
            return GraphicsQuality.Presets[Math.Min(rank + 1, GraphicsQuality.Presets.Count - 1)].Id;
        }
        string Label(string id) => GraphicsQuality.Find(id)?.Label ?? id;
        switch (last.Limit)
        {
            case "at_target" when last.Dips && last.DipLimit == "gpu":
                {
                    var lower = Clamp(Math.Min(RoundFive(eye * Math.Sqrt(last.FpsLow / last.TargetFps)), eye - 5));
                    return new(lower != eye, preset, lower, $"Your last VR session mostly held {last.TargetFps.ToString("0", c)} FPS, but {(last.DipShare * 100).ToString("0", c)}% of seconds dropped (low {last.FpsLow.ToString("0", c)} FPS) with the GPU as the limit, so the VR resolution goes down to {lower}%.");
                }
            case "at_target" when last.Dips && last.DipLimit == "cpu":
                {
                    var lighter = Lighter();
                    return new(lighter != preset, lighter, eye, $"Your last VR session mostly held {last.TargetFps.ToString("0", c)} FPS, but {(last.DipShare * 100).ToString("0", c)}% of seconds dropped with the CPU as the limit. A lower resolution won't help; {Label(lighter)} draws less crowd, grass and trees. Fewer opponents help too.");
                }
            case "at_target" when last.GpuPercent is < 70 && eye < 150 && !last.Dips:
                return new(true, preset, Clamp(eye + 10), $"Your last VR session held {last.TargetFps.ToString("0", c)} FPS with the GPU at {gpu}, so the VR resolution goes up 10% (sharper). Press Recommend again after the next session.");
            case "at_target":
                return Keep($"Your last VR session held {last.TargetFps.ToString("0", c)} FPS with these settings (GPU {gpu}). Keep them.");
            case "gpu":
                {
                    var lower = RoundFive(eye * Math.Sqrt(last.FpsMedian / last.TargetFps) * 0.95);
                    if (lower >= 70) return new(true, preset, Clamp(Math.Min(lower, eye - 5)), $"The GPU was the limit at {rate}, so the VR resolution goes down to {Clamp(Math.Min(lower, eye - 5))}%.");
                    var lighter = Lighter();
                    return new(true, lighter, 80, $"The GPU was the limit at {rate}, even at {eye}%. {Label(lighter)} and 80% resolution are lighter.");
                }
            case "cpu":
                {
                    var lighter = Lighter();
                    return new(lighter != preset, lighter, eye, $"The CPU was the limit at {rate} with the GPU at {gpu}: a lower resolution won't help. {Label(lighter)} draws less crowd, grass and trees; fewer opponents help too.");
                }
            default:
                return new(true, preset, Clamp(RoundFive(eye * 0.9)), $"Below the headset rate at {rate} without one clear limit, so the VR resolution goes down 10%.");
        }
    }
}
