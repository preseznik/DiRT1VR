namespace DiRT1VR;

// Help / About text both launcher UIs show.
internal static class HelpText
{
    public const string Instructions =
        "Before you start\r\n" +
        "  Choose the DiRT folder (with DiRT.exe, version 1.2.0.0 / patch 1.22) and the VR runtime, then click Launch VR.\r\n" +
        "  The launcher puts the mod's d3d9.dll in the game folder for the session and takes it away again afterwards.\r\n\r\n" +
        "In the headset\r\n" +
        "  Menus, chase cameras and replays are on a flat screen ahead of you; in the cockpit the race is in 3D.\r\n\r\n" +
        "Keys in the game (the defaults: the Controls section changes them and adds a wheel or controller recentre button)\r\n" +
        "  Tab            VR settings panel: seat, race HUD, menu screen (arrows change, Enter saves, Esc cancels)\r\n" +
        "  Ctrl+Delete    recentre (the menu screen, or the seat in a race)\r\n" +
        "  Ctrl+numpad    move the seat: 8/2 forward/back, 4/6 left/right, 9/3 up/down, 5 back to the game's camera\r\n" +
        "  Ctrl+F         frame rate display in the headset\r\n" +
        "  Ctrl+F12       3D screenshot (both eyes, Pictures\\DiRT 1 VR)\r\n" +
        "  F9             the race in 3D or on the flat screen\r\n" +
        "  P              Photo Mode in a paused race (or its pause menu row, or the right-stick click): a free camera; P or A saves\r\n" +
        "                 a photo, Esc or B goes back to the pause menu, H or View hides the panel\r\n" +
        "  N              in Photo Mode: DLSS 5 on the photo (on the monitor, with a runtime under Drive -> DLSS 5)\r\n" +
        "  F8             in a race on the monitor: the DLSS 5 while-driving panel (when While driving is on)\r\n\r\n" +
        "Seats\r\n" +
        "  The seat is saved per car. A car without its own seat uses the seat for all cars. The launcher lists and resets them.\r\n\r\n" +
        "If something goes wrong\r\n" +
        "  DiRT runs on the monitor only: the launcher says why when the game closes. Start the headset's software, and choose its\r\n" +
        "    runtime under VR runtime (SteamVR for Windows Mixed Reality, Index, Vive, Pimax; VDXR for Virtual Desktop).\r\n" +
        "  VR starts but crashes or looks wrong: turn off the OpenXR add-ons listed under VR runtime for DiRT, then launch again.\r\n" +
        "  Another d3d9.dll is in the game folder: another mod uses that file; move it out while you play in VR.\r\n" +
        "  The view is off to one side: look ahead and press Ctrl+Delete; move the seat with Tab or Ctrl+numpad.\r\n" +
        "  Low frame rate: lower the eye resolution under VR view and check the numbers with Ctrl+F.\r\n" +
        "  After a crash or a power cut, click Restore original files (launching again also restores first).\r\n" +
        "  Open logs shows the newest session's launcher.log and proxy.log; turn on Diagnostic logging for a bug report.\r\n" +
        "  Clean up… lists what DiRT 1 VR left behind and no longer needs (older logs, downloaded installers, a session's leftovers)\r\n" +
        "  and moves what you tick to the Recycle Bin; saves, settings, seats, controls and profiles are never listed.\r\n";
}

// The CHANGELOG.md shipped next to the launcher.
internal static class Changelog
{
    public static string? Read()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md");
        try { return File.Exists(path) ? Reflow(File.ReadAllText(path)) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // The Markdown's hard-wrapped list items joined into one line each, for a wrapping text box;
    // headings as plain lines, no backticks.
    public static string Reflow(string markdown)
    {
        var lines = new List<string>();
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Replace("`", "");
            if (line.StartsWith("  ") && lines.Count > 0 && lines[^1].Length > 0 && !lines[^1].StartsWith('#'))
                lines[^1] += " " + line.Trim();
            else
                lines.Add(line.TrimStart('#', ' ').Length < line.Length && line.StartsWith('#') ? line.TrimStart('#', ' ').ToUpperInvariant() : line);
        }
        return string.Join("\r\n", lines).Trim() + "\r\n";
    }
}
