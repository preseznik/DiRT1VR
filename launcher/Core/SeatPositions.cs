using System.Globalization;

namespace DiRT1VR;

// %LOCALAPPDATA%\DiRT1VR\seats.txt, written by the renderer (vr_screen.cpp): one line per car,
// "<car> <right> <up> <back>" in centimetres from the game's camera; car "*" is the seat for all
// cars without their own. The launcher lists them and resets (removes) them.
internal sealed record SeatPosition(string Car, double RightCm, double UpCm, double BackCm)
{
    public const string AllCars = "*";

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture,
            $"{(Car == AllCars ? "All cars" : "Car " + Car)}: {RightCm:+0.0;-0.0;0} cm right, {UpCm:+0.0;-0.0;0} cm up, {-BackCm:+0.0;-0.0;0} cm forward");
}

internal static class SeatPositions
{
    public static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR", "seats.txt");
    private static string LegacyPath => Path.Combine(Path.GetDirectoryName(PathName)!, "seat.txt");
    private const string Header = "# DiRT 1 VR seat positions: car, then cm right, up, back of the game's camera. Car * is for all cars.";

    public static List<SeatPosition> Load()
    {
        var seats = new List<SeatPosition>();
        if (File.Exists(PathName))
        {
            foreach (var line in File.ReadAllLines(PathName))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (line.StartsWith('#') || parts.Length != 4) continue;
                if (double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                    double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) &&
                    double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
                    seats.Add(new SeatPosition(parts[0], x, y, z));
            }
        }
        else if (File.Exists(LegacyPath))
        {
            var parts = File.ReadAllText(LegacyPath).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3 &&
                double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) &&
                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
                seats.Add(new SeatPosition(SeatPosition.AllCars, x, y, z));
        }
        return seats;
    }

    // Removes these cars' seats (they then use the seat for all cars, or the game's camera).
    public static void Reset(IEnumerable<string> cars)
    {
        var remove = new HashSet<string>(cars, StringComparer.OrdinalIgnoreCase);
        var kept = Load().Where(seat => !remove.Contains(seat.Car)).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        var temporary = PathName + ".tmp";
        File.WriteAllLines(temporary, kept.Select(seat => string.Create(CultureInfo.InvariantCulture, $"{seat.Car} {seat.RightCm:0.0} {seat.UpCm:0.0} {seat.BackCm:0.0}")).Prepend(Header));
        File.Move(temporary, PathName, true);
        if (remove.Contains(SeatPosition.AllCars) && File.Exists(LegacyPath)) File.Delete(LegacyPath);
    }
}
