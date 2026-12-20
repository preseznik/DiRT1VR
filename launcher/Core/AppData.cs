namespace DiRT1VR;

// Where DiRT 1 VR keeps its own data: %LOCALAPPDATA%\DiRT1VR (settings, logs, session journals,
// downloaded updates, profiles). DIRT1VR_DATA_DIR: another folder, for tests (the player's data
// is then never read or changed).
internal static class AppData
{
    public static string Root => Environment.GetEnvironmentVariable("DIRT1VR_DATA_DIR") is { Length: > 0 } other
        ? Path.GetFullPath(other)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT1VR");
}
