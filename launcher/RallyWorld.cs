using System.Globalization;
using System.Text.Json;

namespace DiRT1VR;

// The player's own Rally World single race lists, as the mod's scan wrote them (DIRT1VR_DIRECT_SCAN):
// they depend on what the save has unlocked, so the launcher offers only what DiRT will.
// Every id is DiRT's database name (cmr6db_...), which the direct start looks for in the menus.
internal sealed record RallyCountry(string Id, List<string> Tracks);
internal sealed record RallyClass(string Id, List<string> Cars);
internal sealed record RallyDiscipline(string Id, List<RallyCountry> Countries, List<RallyClass> Classes);

internal static class RallyWorld
{
    public static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR", "rallyworld.json");

    public static List<RallyDiscipline> Load(string? path = null)
    {
        var list = new List<RallyDiscipline>();
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path ?? PathName));
            foreach (var d in document.RootElement.GetProperty("disciplines").EnumerateArray())
            {
                var countries = d.GetProperty("countries").EnumerateArray()
                    .Select(c => new RallyCountry(c.GetProperty("id").GetString() ?? "", c.GetProperty("tracks").EnumerateArray().Select(t => t.GetString() ?? "").ToList()))
                    .ToList();
                var classes = d.GetProperty("classes").EnumerateArray()
                    .Select(c => new RallyClass(c.GetProperty("id").GetString() ?? "", c.GetProperty("cars").EnumerateArray().Select(t => t.GetString() ?? "").ToList()))
                    .ToList();
                list.Add(new RallyDiscipline(d.GetProperty("id").GetString() ?? "", countries, classes));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            list.Clear();
        }
        return list;
    }

    // "cmr6db_CORR_Truck_class_name" -> "CORR Truck", "cmr6db_discipline_name_string_crossover" -> "Crossover".
    public static string Pretty(string id)
    {
        var name = id.StartsWith("cmr6db_", StringComparison.Ordinal) ? id[7..] : id;
        foreach (var prefix in new[] { "discipline_name_string_" })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) name = name[prefix.Length..];
        foreach (var suffix in new[] { "_vehicle_class_name", "_vehicle_class_string", "_class_name", "_discipline_name", "_region_name", "_name", "_string", "_class" })
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && name.Length > suffix.Length) { name = name[..^suffix.Length]; break; }
        name = name.Replace('_', ' ').Trim();
        if (name.Length == 0) return id;
        // Lower-case words get a capital first letter; CORR, T1, 4WD stay as they are.
        return char.ToUpper(name[0], CultureInfo.InvariantCulture) + name[1..];
    }

    // The launcher setting: discipline|country|track|class|car.
    public static string Event(string discipline, string country, string track, string carClass, string car) =>
        string.Join('|', discipline, country, track, carClass, car);
}
