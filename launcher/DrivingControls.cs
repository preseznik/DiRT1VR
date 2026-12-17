using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace DiRT1VR;

// One captured binding. Input and Calibration use the capture helper's names (DrivingInput.cs,
// shared with GRID2VR): di_x_axis, di_button_3, di_dpad_0_up, xinput_right_trigger, vk_code_0x41;
// uniDirPos/uniDirNeg/biDirLower/biDirUpper. GameInput/GameCalibration turn them into DiRT's own.
internal sealed record DrivingBinding
{
    public string Action { get; init; } = "";
    public string DeviceId { get; init; } = "";
    public string Device { get; init; } = "";      // DirectInput product name: DiRT's deviceName
    public string DeviceType { get; init; } = "";  // product GUID, "xinput_pad" or "keyboard"
    public string Input { get; init; } = "";
    public string Calibration { get; init; } = "uniDirPos";
    public decimal DeadZone { get; init; }
    public decimal Saturation { get; init; } = 1;
    [JsonIgnore] public bool Keyboard => DeviceType == "keyboard";
}

internal sealed record DrivingWizardBatch(string Name, string Summary, string[] Actions);

// Driving controls set in the launcher. DiRT 1 reads its controls from ActionMap\*.xml, one map per
// device (deviceType: the DirectInput product name, "win_xinput" or "Keyboard"), listed in
// ActionMap\actionMapPaths.xml. For a session the launcher writes a map per bound device, made from
// the game's own map for that device (so every action it does not set stays as the game has it),
// and lists it instead of the game's one; both files are put back afterwards (SessionJournal).
internal sealed class DrivingControls
{
    public bool Enabled { get; set; }
    public List<DrivingBinding> Bindings { get; set; } = [];

    // DiRT 1's driving actions (actionMapPreset0.xml). It has no clutch or H-pattern gears.
    public static readonly string[] Actions = ["Steer Left", "Steer Right", "Accelerate", "Brake", "Hand Brake", "Gear Up", "Gear Down",
        "Change View", "Look Back", "Look Left", "Look Right", "Pause"];
    internal static readonly DrivingWizardBatch[] WizardBatches =
    [
        new("Driving", "steering, pedals, handbrake and gears", ["Steer Left", "Steer Right", "Accelerate", "Brake", "Hand Brake", "Gear Up", "Gear Down"]),
        new("Camera and pause", "change view, look back/left/right and pause", ["Change View", "Look Back", "Look Left", "Look Right", "Pause"]),
    ];
    public static readonly string[] Calibrations = ["uniDirPos", "uniDirNeg", "biDirLower", "biDirUpper"];
    internal static readonly string[] XboxAxes = ["xinput_left_stick_x", "xinput_left_stick_y", "xinput_right_stick_x", "xinput_right_stick_y", "xinput_left_trigger", "xinput_right_trigger"];
    internal static readonly string[] DirectAxes = ["di_x_axis", "di_y_axis", "di_z_axis", "di_x_axis_rotation", "di_y_axis_rotation", "di_z_axis_rotation", "di_slider_0", "di_slider_1"];
    internal static readonly string[] XboxButtons = ["xinput_dpad_up", "xinput_dpad_down", "xinput_dpad_left", "xinput_dpad_right", "xinput_button_start", "xinput_button_back", "xinput_button_left_stick", "xinput_button_right_stick", "xinput_button_left_shoulder", "xinput_button_right_shoulder", "", "", "xinput_button_a", "xinput_button_b", "xinput_button_x", "xinput_button_y"];

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    public static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR", "driving-controls.json");

    public static DrivingControls Load(string? path = null)
    {
        path ??= PathName;
        try
        {
            if (File.Exists(path))
            {
                var value = JsonSerializer.Deserialize<DrivingControls>(File.ReadAllText(path), Json) ?? new();
                value.Bindings = value.Bindings.Where(b => b is not null && Valid(b)).ToList();
                return value;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        var temporary = PathName + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Json));
        File.Move(temporary, PathName, true);
    }

    public void Assign(DrivingBinding binding)
    {
        Bindings.RemoveAll(b => b.Action == binding.Action && StringComparer.OrdinalIgnoreCase.Equals(b.DeviceId, binding.DeviceId));
        Bindings.Add(binding);
    }

    public static bool Valid(DrivingBinding b) =>
        Actions.Contains(b.Action) && Calibrations.Contains(b.Calibration) && b.Device.Length is > 0 and <= 260 && !b.Device.Any(char.IsControl)
        && b.DeadZone is >= 0 and <= .9m && b.Saturation is >= .1m and <= 1 && b.DeadZone < b.Saturation && GameInput(b) is not null;

    public List<string> Problems()
    {
        var problems = new List<string>();
        foreach (var device in Bindings.GroupBy(b => b.DeviceId, StringComparer.OrdinalIgnoreCase))
        {
            var left = device.FirstOrDefault(b => b.Action == "Steer Left");
            var right = device.FirstOrDefault(b => b.Action == "Steer Right");
            if (left is not null && right is not null && left.Input == right.Input && left.Calibration == right.Calibration)
                problems.Add($"{device.First().Device}: left and right steering use the same direction. Bind steering again.");
        }
        return problems;
    }

    public static List<DrivingBinding> XboxPreset()
    {
        var result = new List<DrivingBinding>();
        void Add(string action, string input, string calibration = "uniDirPos", decimal dead = 0) => result.Add(new()
            { Action = action, Device = "Xbox controller", DeviceId = "xinput:0", DeviceType = "xinput_pad", Input = "xinput_" + input, Calibration = calibration, DeadZone = dead });
        Add("Steer Left", "left_stick_x", "biDirLower", .1m); Add("Steer Right", "left_stick_x", "biDirUpper", .1m);
        Add("Accelerate", "right_trigger"); Add("Brake", "left_trigger"); Add("Hand Brake", "button_b");
        Add("Gear Up", "button_a"); Add("Gear Down", "button_x"); Add("Change View", "button_y");
        Add("Look Back", "button_right_stick"); Add("Pause", "button_start");
        return result;
    }

    // ---- DiRT's names

    // The map's deviceType/deviceName for a binding's device.
    public static string GameDevice(DrivingBinding b) => b.Keyboard ? "Keyboard" : b.DeviceType == "xinput_pad" ? "win_xinput" : b.Device;

    public static string GameCalibration(string calibration) => calibration switch
    {
        "uniDirNeg" => "uniDirectionalNegative", "biDirLower" => "biDirectionalLower", "biDirUpper" => "biDirectionalUpper", _ => "uniDirectionalPositive",
    };

    private static readonly Dictionary<string, string> DirectAxisNames = new()
    {
        ["di_x_axis"] = "axisX", ["di_y_axis"] = "axisY", ["di_z_axis"] = "axisZ", ["di_x_axis_rotation"] = "axisRx",
        ["di_y_axis_rotation"] = "axisRy", ["di_z_axis_rotation"] = "axisRz", ["di_slider_0"] = "axisSlider0", ["di_slider_1"] = "axisSlider1",
    };
    private static readonly Dictionary<string, string> XboxNames = new()
    {
        ["xinput_left_stick_x"] = "analogLeftStickX", ["xinput_left_stick_y"] = "analogLeftStickY", ["xinput_right_stick_x"] = "analogRightStickX",
        ["xinput_right_stick_y"] = "analogRightStickY", ["xinput_left_trigger"] = "buttonLeftTrigger", ["xinput_right_trigger"] = "buttonRightTrigger",
        ["xinput_dpad_up"] = "buttonDPadUp", ["xinput_dpad_down"] = "buttonDPadDown", ["xinput_dpad_left"] = "buttonDPadLeft", ["xinput_dpad_right"] = "buttonDPadRight",
        ["xinput_button_start"] = "buttonStart", ["xinput_button_back"] = "buttonBack", ["xinput_button_left_stick"] = "buttonLeftThumb",
        ["xinput_button_right_stick"] = "buttonRightThumb", ["xinput_button_left_shoulder"] = "buttonLeftShoulder", ["xinput_button_right_shoulder"] = "buttonRightShoulder",
        ["xinput_button_a"] = "buttonA", ["xinput_button_b"] = "buttonB", ["xinput_button_x"] = "buttonX", ["xinput_button_y"] = "buttonY",
    };

    // DiRT's axisName for a binding, or null when it has none.
    public static string? GameInput(DrivingBinding b)
    {
        if (b.Keyboard) return KeyName(b.Input);
        if (b.DeviceType == "xinput_pad") return XboxNames.TryGetValue(b.Input, out var x) ? "win_con_xi_" + x : null;
        if (DirectAxisNames.TryGetValue(b.Input, out var axis)) return "win_con_di_" + axis;
        if (b.Input.StartsWith("di_button_", StringComparison.Ordinal) && int.TryParse(b.Input[10..], NumberStyles.None, CultureInfo.InvariantCulture, out var button) && button < 128)
            return "win_con_di_button" + button.ToString(CultureInfo.InvariantCulture);
        var parts = b.Input.Split('_'); // di_dpad_0_up
        if (parts is ["di", "dpad", [>= '0' and <= '3'] pov, "up" or "down" or "left" or "right"]) return $"win_con_di_axisDPad{pov}{parts[3]}";
        return null;
    }

    public static string? KeyInput(Keys key)
    {
        var value = (int)(key & Keys.KeyCode);
        if ((key & Keys.Modifiers) != 0 || KeyName("vk_code_0x" + value.ToString("X2", CultureInfo.InvariantCulture)) is null) return null;
        return "vk_code_0x" + value.ToString("X2", CultureInfo.InvariantCulture);
    }

    // DiRT's keyboard names (win_key_*), as in its own maps.
    private static string? KeyName(string input)
    {
        if (!input.StartsWith("vk_code_0x", StringComparison.Ordinal) || !int.TryParse(input[10..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code)) return null;
        var key = (Keys)code;
        if (key is >= Keys.A and <= Keys.Z) return "win_key_" + key.ToString().ToLowerInvariant();
        if (key is >= Keys.D0 and <= Keys.D9) return "win_key_" + (code - (int)Keys.D0).ToString(CultureInfo.InvariantCulture);
        if (key is >= Keys.F1 and <= Keys.F12) return "win_key_" + key.ToString().ToLowerInvariant();
        if (key is >= Keys.NumPad0 and <= Keys.NumPad9) return "win_key_numpad" + (code - (int)Keys.NumPad0).ToString(CultureInfo.InvariantCulture);
        return key switch
        {
            Keys.Escape => "win_key_escape", Keys.Space => "win_key_space", Keys.Up => "win_key_up", Keys.Down => "win_key_down",
            Keys.Left => "win_key_left", Keys.Right => "win_key_right", Keys.Return => "win_key_return", Keys.Tab => "win_key_tab",
            Keys.Home => "win_key_home", Keys.End => "win_key_end", Keys.Delete => "win_key_delete", Keys.Insert => "win_key_insert",
            Keys.PageUp => "win_key_pageUp", Keys.PageDown => "win_key_pageDown", Keys.Back => "win_key_back",
            Keys.LShiftKey or Keys.ShiftKey => "win_key_lShift", Keys.RShiftKey => "win_key_rShift",
            Keys.LControlKey or Keys.ControlKey => "win_key_lControl", Keys.RControlKey => "win_key_rControl",
            _ => null,
        };
    }

    // ---- The session's ActionMap files

    internal const string PathsFile = @"ActionMap\actionMapPaths.xml";

    // The game's map file (relative, e.g. ActionMap\actionMapPreset1.xml) for each deviceType it lists.
    internal static Dictionary<string, string> GameMaps(string game)
    {
        var maps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var paths = XDocument.Load(SessionJournal.CheckRelative(game, PathsFile));
        foreach (var entry in paths.Root!.Elements("xml"))
        {
            var file = ((string?)entry.Attribute("filename") ?? "").Replace('/', '\\');
            var full = SessionJournal.CheckRelative(game, file);
            if (!File.Exists(full)) continue;
            try
            {
                var type = (string?)LoadMap(full).Root?.Attribute("deviceType");
                if (!string.IsNullOrEmpty(type)) maps.TryAdd(type, file);
            }
            catch (System.Xml.XmlException) { }
        }
        return maps;
    }

    // DiRT's map files start with a comment before the root and carry no declaration.
    private static XDocument LoadMap(string path) => XDocument.Parse(File.ReadAllText(path));

    // The session's maps: file name (relative to the game) -> content, and the new paths file.
    // A device the game has a map for gets that map with the launcher's actions replaced; another
    // device gets a map of its own. Null when nothing is enabled or bound.
    internal (Dictionary<string, string> Maps, string Paths, List<string> Notes)? SessionFiles(string game)
    {
        var bindings = Bindings.Where(Valid).ToList();
        if (!Enabled || bindings.Count == 0) return null;
        var notes = new List<string>();
        var gameMaps = GameMaps(game);
        var maps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var replaced = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // game file -> ours
        var index = 0;
        // DiRT drives from one controller's map, but each of its axes names its own device: the
        // wheel's map (the steering device's) also carries the pedals' and shifter's bindings.
        var controllers = bindings.Where(b => !b.Keyboard).ToList();
        var primary = controllers.FirstOrDefault(b => b.Action.StartsWith("Steer", StringComparison.Ordinal)) ?? controllers.FirstOrDefault();
        string MapOf(DrivingBinding b) => b.Keyboard ? "Keyboard" : GameDevice(primary!);
        foreach (var device in bindings.GroupBy(MapOf, StringComparer.OrdinalIgnoreCase))
        {
            XDocument map;
            if (gameMaps.TryGetValue(device.Key, out var gameFile))
                map = LoadMap(SessionJournal.CheckRelative(game, gameFile));
            else
                map = new XDocument(new XElement("ActionMap", new XAttribute("deviceType", device.Key), new XAttribute("schemeType", device.Key),
                    new XAttribute("priority", "1")));
            var root = map.Root!;
            foreach (var action in device.GroupBy(b => b.Action))
            {
                root.Elements("Action").Where(a => (string?)a.Attribute("actionName") == action.Key).Remove();
                var element = new XElement("Action", new XAttribute("actionName", action.Key));
                foreach (var b in action)
                    element.Add(new XElement("Axis", new XAttribute("axisName", GameInput(b)!), new XAttribute("deviceName", GameDevice(b)),
                        new XAttribute("baseCalibration", GameCalibration(b.Calibration)),
                        new XAttribute("deadZone", b.DeadZone.ToString("0.0##", CultureInfo.InvariantCulture)),
                        new XAttribute("saturation", b.Saturation.ToString("0.0##", CultureInfo.InvariantCulture))));
                root.AddFirst(element);
            }
            var name = $@"ActionMap\dirt1vr_actionMap{index++}.xml";
            maps[name] = "<!-- Written by DiRT 1 VR for one session (driving controls); removed afterwards. -->\r\n" + root.ToString();
            if (gameFile is not null) replaced[gameFile] = name;
            var devices = string.Join(", ", device.Select(b => b.Device).Distinct(StringComparer.OrdinalIgnoreCase));
            notes.Add($"Driving controls in the {device.Key} map: {device.Count()} binding(s) from {devices}{(gameFile is null ? "" : $", over the game's {Path.GetFileName(gameFile)}")}.");
        }
        var pathsDoc = XDocument.Load(SessionJournal.CheckRelative(game, PathsFile));
        var dataset = pathsDoc.Root!;
        foreach (var entry in dataset.Elements("xml").ToList())
        {
            var file = ((string?)entry.Attribute("filename") ?? "").Replace('/', '\\');
            if (replaced.TryGetValue(file, out var ours)) entry.SetAttributeValue("filename", ours.Replace('\\', '/').ToLowerInvariant());
        }
        foreach (var name in maps.Keys.Where(n => !replaced.ContainsValue(n)))
            dataset.Add(new XElement("xml", new XAttribute("processor", "ActionMap"), new XAttribute("filename", name.Replace('\\', '/').ToLowerInvariant()),
                new XAttribute("map", "UPDATE"), new XAttribute("pool", "TEMPORARY")));
        var builder = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n");
        builder.Append(dataset.ToString());
        return (maps, builder.ToString(), notes);
    }
}

// Binding wizard progress, one batch at a time (as GRID2VR's): every batch after the first waits
// for Accept or Skip; a skipped or unfinished batch leaves its bindings as they were.
internal sealed class DrivingWizard
{
    private readonly List<DrivingBinding> kept = [], pending = [];
    public IReadOnlyList<DrivingWizardBatch> Batches { get; }
    public int BatchIndex { get; private set; }
    public int Step { get; private set; }
    public bool Asking { get; private set; }
    public bool Done { get; private set; }
    public DrivingWizardBatch Batch => Batches[BatchIndex];
    public string? Action => Asking || Done ? null : Batch.Actions[Step];
    public IReadOnlyList<DrivingBinding> Bindings => kept;
    public DrivingWizard(IReadOnlyList<DrivingWizardBatch> batches) => Batches = batches;
    public void Record(DrivingBinding? binding)
    {
        if (Action is null) return;
        if (binding is not null) pending.Add(binding);
        if (++Step < Batch.Actions.Length) return;
        kept.AddRange(pending); pending.Clear(); Advance();
    }
    public void Accept() => Asking = false;
    public void Skip() { if (Asking) Advance(); }
    public void Finish() { pending.Clear(); Asking = false; Done = true; }
    private void Advance()
    {
        Step = 0;
        if (BatchIndex + 1 < Batches.Count) { ++BatchIndex; Asking = true; }
        else { Asking = false; Done = true; }
    }
}
