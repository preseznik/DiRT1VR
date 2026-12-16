using System.Text.Json;

namespace DiRT1VR;

internal sealed class LauncherSettings
{
    public string? GameFolder { get; set; }
    public int EyePercent { get; set; } = 100;
    public int ScreenDistanceCm { get; set; } = 220;
    public int ScreenWidthCm { get; set; } = 280;

    private static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR", "settings.json");

    public static LauncherSettings Load()
    {
        try
        {
            if (File.Exists(PathName)) return JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(PathName)) ?? new();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        File.WriteAllText(PathName, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
