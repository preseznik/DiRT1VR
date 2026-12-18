using System.Buffers.Binary;
using System.Text;

namespace DiRT1VR;

// DiRT's game database (database\cmr6game.bin), read without the game: the Rally World single race
// lists follow from it and the save's unlocks (SaveSummary), the same lists the game's menus show.
// The file is Codemasters' binary XML ("\x1A\"Rr"): a header, then the strings (0-terminated),
// their offsets (not needed), the elements (name, value, attribute count and start, child count and
// start: six i32) and the attributes (name, value). The root's children are the table rows.
internal sealed class GameDatabase
{
    private readonly Dictionary<string, List<Dictionary<string, string>>> tables = new(StringComparer.Ordinal);

    public static string PathIn(string game) => Path.Combine(game.Trim(), "database", "cmr6game.bin");

    private static readonly Dictionary<string, (DateTime Time, GameDatabase Database)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static GameDatabase Load(string game)
    {
        var path = PathIn(game);
        var time = File.GetLastWriteTimeUtc(path);
        lock (Cache)
        {
            if (Cache.TryGetValue(path, out var known) && known.Time == time) return known.Database;
            var database = Parse(File.ReadAllBytes(path));
            Cache[path] = (time, database);
            return database;
        }
    }

    public IReadOnlyList<Dictionary<string, string>> Rows(string table) => tables.TryGetValue(table, out var rows) ? rows : [];

    public static GameDatabase Parse(byte[] data)
    {
        if (data.Length < 32 || data[0] != 0x1A || data[1] != 0x22 || data[2] != 0x52 || data[3] != 0x72)
            throw new InvalidDataException("cmr6game.bin is not DiRT's game database.");
        var at = 16;
        int I32() { var v = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at, 4)); at += 4; return v; }
        I32();
        var size = I32();
        var end = at + size;
        if (size < 0 || end > data.Length) throw new InvalidDataException("cmr6game.bin is cut short.");
        var strings = new List<string>();
        while (at < end)
        {
            var stop = Array.IndexOf(data, (byte)0, at, end - at);
            if (stop < 0) stop = end;
            strings.Add(Encoding.UTF8.GetString(data, at, stop - at));
            at = stop + 1;
        }
        at = end;
        I32();
        var offsets = I32();
        at += offsets;
        I32();
        var elementCount = I32() / 24;
        var elements = new int[elementCount][];
        for (var i = 0; i < elementCount; i++)
        {
            elements[i] = new int[6];
            for (var k = 0; k < 6; k++) elements[i][k] = I32();
        }
        string Text(int id) => id >= 0 && id < strings.Count ? strings[id] : "";
        var database = new GameDatabase();
        if (elementCount == 0) return database;
        var root = elements[0];
        for (var r = root[5]; r < root[5] + root[4] && r < elementCount; r++)
        {
            var row = elements[r];
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var f = row[5]; f < row[5] + row[4] && f < elementCount; f++)
                fields[Text(elements[f][0])] = elements[f][1] > 0 && elements[f][4] == 0 ? Text(elements[f][1]) : "";
            var table = Text(row[0]);
            if (!database.tables.TryGetValue(table, out var rows)) database.tables[table] = rows = [];
            rows.Add(fields);
        }
        return database;
    }

    private static readonly (string Discipline, string Class)[] ExtraClasses =
        [("cmr6db_rallycross_string", "cmr6db_corr_class_1_buggy_vehicle_class_name")];

    // The Rally World single race lists for a save's unlocks: each discipline of the Single Race
    // career, its unlocked tracks by country, and its car classes (those the main career races it in)
    // that have an unlocked car.
    // Rally World's career names in the database: its Single Race, and its Time Trial (one
    // championship whose event holds one race per discipline, rally stages and hill climbs too).
    public const string SingleRaceCareer = "cmr6db_Single_Race_career_name", TimeTrialCareer = "cmr6db_time_trial_career_name";

    public List<RallyDiscipline> RallyWorld(IReadOnlyDictionary<int, bool> unlocks, string career = SingleRaceCareer)
    {
        static string F(Dictionary<string, string> row, string name) => row.TryGetValue(name, out var v) ? v : "";
        Dictionary<string, Dictionary<string, string>> ById(string table) =>
            Rows(table).Where(r => F(r, "id").Length > 0).GroupBy(r => F(r, "id")).ToDictionary(g => g.Key, g => g.First());
        var granted = unlocks.Where(u => u.Value).Select(u => u.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToHashSet();
        var tracks = ById("track");
        var models = ById("track_model");
        var vehicles = ById("vehicle");
        var classes = ById("vehicle_class");
        var countries = ById("country");
        var disciplines = ById("discipline");
        var championships = ById("championship");
        var openTracks = Rows("track_unlock").Where(r => granted.Contains(F(r, "unlock_id"))).Select(r => F(r, "track_id")).ToHashSet();
        var openVehicles = Rows("vehicle_unlock").Where(r => granted.Contains(F(r, "unlock_id"))).Select(r => F(r, "vehicle_id")).ToHashSet();

        var eventsOf = Rows("event").ToLookup(r => F(r, "championship_id"));
        var racesOf = Rows("race").ToLookup(r => F(r, "event_id"));
        var groupsOf = Rows("session_group").ToLookup(r => F(r, "race_id"));
        var tiersOf = Rows("career_tier").ToLookup(r => F(r, "career_id"));
        var championshipsOf = Rows("tier_championship").ToLookup(r => F(r, "tier_id"));
        IEnumerable<string> Championships(string careerName)
        {
            var career = Rows("career").FirstOrDefault(r => F(r, "name_string_id") == careerName);
            if (career is null) return [];
            return tiersOf[F(career, "id")].SelectMany(t => championshipsOf[F(t, "tier_id")]).Select(c => F(c, "championship_id")).Distinct();
        }
        IEnumerable<(string Discipline, Dictionary<string, string> Race)> Races(string championship) =>
            eventsOf[championship].SelectMany(e => racesOf[F(e, "id")]).Select(r => (F(r, "discipline_id"), r));

        // The car classes each discipline is raced with in the main career.
        var classesOf = new Dictionary<string, HashSet<string>>();
        foreach (var c in Championships("cmr6db_Pyramid_Career"))
        {
            if (!championships.TryGetValue(c, out var championship)) continue;
            foreach (var (discipline, _) in Races(c))
            {
                if (!classesOf.TryGetValue(discipline, out var set)) classesOf[discipline] = set = [];
                set.Add(F(championship, "car_class_id"));
            }
        }

        // Checked against DiRT's own menus with every unlock granted: Rallycross also offers the CORR
        // class 1 buggies, which no career championship races there.
        foreach (var (disciplineName, className) in ExtraClasses)
        {
            var d = disciplines.Values.FirstOrDefault(r => F(r, "name_string_id") == disciplineName);
            var k = classes.Values.FirstOrDefault(r => F(r, "name_string_id") == className);
            if (d is null || k is null) continue;
            if (!classesOf.TryGetValue(F(d, "id"), out var set)) classesOf[F(d, "id")] = set = [];
            set.Add(F(k, "id"));
        }

        var result = new List<RallyDiscipline>();
        var seen = new HashSet<string>();
        // Per discipline, in the order the career's championships and races list them.
        var byDiscipline = new Dictionary<string, SortedDictionary<string, SortedSet<string>>>();
        var order = new List<string>();
        foreach (var c in Championships(career))
        {
            foreach (var (d, race) in Races(c))
            {
                if (!byDiscipline.TryGetValue(d, out var byCountry))
                {
                    byDiscipline[d] = byCountry = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                    order.Add(d);
                }
                foreach (var group in groupsOf[F(race, "id")])
                {
                    if (!models.TryGetValue(F(group, "track_model_id"), out var model)) continue;
                    var trackId = F(model, "track_id");
                    if (!openTracks.Contains(trackId) || !tracks.TryGetValue(trackId, out var track)) continue;
                    if (!countries.TryGetValue(F(track, "country_id"), out var country)) continue;
                    var name = F(country, "name_string_id");
                    if (!byCountry.TryGetValue(name, out var list)) byCountry[name] = list = new(StringComparer.Ordinal);
                    list.Add(F(track, "name_string_id"));
                }
            }
        }
        foreach (var discipline in order)
        {
            var byCountry = byDiscipline[discipline];
            if (!disciplines.TryGetValue(discipline, out var disciplineRow) || !seen.Add(discipline)) continue;
            var classList = new List<RallyClass>();
            foreach (var classId in (classesOf.TryGetValue(discipline, out var set) ? set : []).OrderBy(id => int.TryParse(id, out var n) ? n : int.MaxValue))
            {
                if (!classes.TryGetValue(classId, out var classRow)) continue;
                var cars = vehicles.Values.Where(v => F(v, "vehicle_class_id") == classId && openVehicles.Contains(F(v, "id")))
                    .Select(v => F(v, "car_model_name_string_id")).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
                if (cars.Count > 0) classList.Add(new(F(classRow, "name_string_id"), cars));
            }
            if (byCountry.Count == 0 || classList.Count == 0) continue;
            result.Add(new(F(disciplineRow, "name_string_id"), byCountry.Select(p => new RallyCountry(p.Key, p.Value.ToList())).ToList(), classList));
        }
        return result;
    }

    // The database ids of a direct start's choice (discipline|country|track|class|car names) as the
    // renderer takes them: "discipline|track[,track]|vehicle" (the car in its first livery);
    // null when a name is not in the database.
    public string? DirectStartIds(string choice)
    {
        static string F(Dictionary<string, string> row, string name) => row.TryGetValue(name, out var v) ? v : "";
        var parts = choice.Split('|');
        if (parts.Length < 5) return null;
        var discipline = Rows("discipline").FirstOrDefault(r => F(r, "name_string_id") == parts[0]);
        var country = Rows("country").FirstOrDefault(r => F(r, "name_string_id") == parts[1]);
        var vehicleClass = Rows("vehicle_class").FirstOrDefault(r => F(r, "name_string_id") == parts[3]);
        if (discipline is null || country is null || vehicleClass is null) return null;
        var tracks = Rows("track").Where(r => F(r, "name_string_id") == parts[2] && F(r, "country_id") == F(country, "id")).Select(r => F(r, "id")).ToList();
        var vehicle = Rows("vehicle")
            .Where(r => F(r, "car_model_name_string_id") == parts[4] && F(r, "vehicle_class_id") == F(vehicleClass, "id"))
            .OrderBy(r => int.TryParse(F(r, "livery_index"), out var n) ? n : int.MaxValue)
            .ThenBy(r => int.TryParse(F(r, "id"), out var n) ? n : int.MaxValue)
            .FirstOrDefault();
        if (tracks.Count == 0 || vehicle is null) return null;
        return $"{F(discipline, "id")}|{string.Join(",", tracks.Take(8))}|{F(vehicle, "id")}";
    }
}
