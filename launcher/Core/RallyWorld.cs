using System.Globalization;
using System.Text.Json;

namespace DiRT1VR;

// The player's own Rally World single race lists: they depend on what the save has unlocked, so the
// launcher offers only what DiRT will. Read from DiRT's save and game database (Read); the mod's scan
// in DiRT (DIRT1VR_DIRECT_SCAN, rallyworld.json) stays as the fallback when those cannot be read.
// Every id is DiRT's database name (cmr6db_...), which the direct start looks for in the menus.
internal sealed record RallyCountry(string Id, List<string> Tracks);
internal sealed record RallyClass(string Id, List<string> Cars);
internal sealed record RallyDiscipline(string Id, List<RallyCountry> Countries, List<RallyClass> Classes);

internal sealed record RallyWorldLists(List<RallyDiscipline> Disciplines, string Note, bool FromSave);

internal static class RallyWorld
{
    // The lists for DiRT's save as it is now, without starting DiRT; the scan's file when the save or
    // the database cannot be read.
    public static RallyWorldLists Read(string? game, bool timeTrial = false)
    {
        if (!GameInstall.LooksLikeGame(game)) return new([], "Choose the DiRT folder first (Game, above).", false);
        if (timeTrial) return ReadTimeTrial(game!);
        string problem;
        try
        {
            var database = GameDatabase.Load(game!);
            var live = GameProfiles.Live(game!, out var saveProblem);
            if (saveProblem is null && live is null)
                return new([], "DiRT has no save yet (a new career): launch DiRT once without Direct start and make your profile on its title screen. Then pick a race here.", true);
            if (saveProblem is null)
            {
                var lists = database.RallyWorld(live!.Unlocks);
                if (lists.Count > 0)
                    return new(lists, $"The events your save has unlocked ({LauncherState.SaveLine(live)}), read from the save itself. Unlock more in DiRT and they show here next time.", true);
                problem = "the game's database lists no Rally World events";
            }
            else problem = saveProblem;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            problem = error.Message;
        }
        var scanned = Load();
        return scanned.Count > 0
            ? new(scanned, $"Could not read your save directly ({problem.TrimEnd('.')}). These events were read in DiRT on {File.GetLastWriteTime(PathName):g}; Read the events in DiRT refreshes them.", false)
            : new([], $"Could not read your save directly ({problem.TrimEnd('.')}). Read the events in DiRT instead: DiRT opens on the monitor for about a minute, reads them and closes.", false);
    }

    // Rally World's Time Trial lists, from the save and the database only (the scan in DiRT reads
    // the single race's).
    private static RallyWorldLists ReadTimeTrial(string game)
    {
        try
        {
            var database = GameDatabase.Load(game);
            var live = GameProfiles.Live(game, out var saveProblem);
            if (saveProblem is null && live is null)
                return new([], "DiRT has no save yet (a new career): launch DiRT once without Direct start and make your profile on its title screen. Then pick a time trial here.", true);
            if (saveProblem is not null) return new([], $"Could not read your save ({saveProblem.TrimEnd('.')}), so the time trials it has unlocked are unknown.", true);
            var lists = database.RallyWorld(live!.Unlocks, GameDatabase.TimeTrialCareer);
            return lists.Count > 0
                ? new(lists, $"Rally World's Time Trial: the stages and tracks your save has unlocked ({LauncherState.SaveLine(live)}), alone against the clock.", true)
                : new([], "The game's database lists no Time Trial events.", true);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return new([], $"Could not read the time trials ({error.Message.TrimEnd('.')}).", true);
        }
    }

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

    // A failed scan's reason, written by the renderer next to the lists.
    public static string ErrorPathName => PathName + ".error";

    // The name DiRT shows: its texts know a car as "131" (Fiat 131 Abarth) and the rest by the
    // database name ("cmr6db_Otay_Valley_1": San Ysidro Mountains). Unknown: a tidied id.
    public static string Name(string id, IReadOnlyDictionary<string, string> texts)
    {
        var bare = id.StartsWith("cmr6db_", StringComparison.Ordinal) ? id[7..] : id;
        if (texts.TryGetValue(bare, out var name) && name.Length > 0 && !name.StartsWith('!')) return name;
        if (texts.TryGetValue(id, out name) && name.Length > 0 && !name.StartsWith('!')) return name;
        return Pretty(id);
    }

    // When the game last saved (the lists can grow after it): the newest file in savegame\.
    public static DateTime? LastSave(string? game)
    {
        try
        {
            var folder = string.IsNullOrWhiteSpace(game) ? null : Path.Combine(game.Trim(), "savegame");
            if (folder is null || !Directory.Exists(folder)) return null;
            return new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Select(f => f.LastWriteTime).DefaultIfEmpty().Max() is var t && t != default ? t : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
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
