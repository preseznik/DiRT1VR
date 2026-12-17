using System.Diagnostics;

namespace DiRT1VR;

// Help / About: the version and commit, links, the instructions (keys), and What's new (the
// CHANGELOG's sections). Opened by the Help button, and once after an update on What's new.
internal sealed class AboutForm : Form
{
    public const string Instructions =
        "Before you start\r\n" +
        "  Choose the DiRT folder (with DiRT.exe, version 1.2.0.0 / patch 1.21) and the VR runtime, then click Launch VR.\r\n" +
        "  The launcher puts the mod's d3d9.dll in the game folder for the session and takes it away again afterwards.\r\n\r\n" +
        "In the headset\r\n" +
        "  Menus, chase cameras and replays are on a flat screen ahead of you; in the cockpit the race is in 3D.\r\n\r\n" +
        "Keys in the game (the defaults: the Controls section changes them and adds a wheel or controller recentre button)\r\n" +
        "  Tab            VR settings panel: seat, race HUD, menu screen (arrows change, Enter saves, Esc cancels)\r\n" +
        "  Ctrl+Delete    recentre (the menu screen, or the seat in a race)\r\n" +
        "  Ctrl+numpad    move the seat: 8/2 forward/back, 4/6 left/right, 9/3 up/down, 5 back to the game's camera\r\n" +
        "  Ctrl+F         frame rate display in the headset\r\n" +
        "  Ctrl+F12       3D screenshot (both eyes, Pictures\\DiRT 1 VR)\r\n" +
        "  F9             the race in 3D or on the flat screen\r\n\r\n" +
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
        "  Open logs shows the newest session's launcher.log and proxy.log; turn on Diagnostic logging for a bug report.\r\n";

    public AboutForm(int tab = 0)
    {
        Text = "DiRT 1 VR — Help / About";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 600);
        MinimumSize = new Size(520, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Load += (_, _) => { if (Theme.On) { BackColor = Theme.Paper; Theme.Apply(this); } };

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var about = new TabPage("About") { Padding = new Padding(16), AutoScroll = true };
        var help = new TabPage("Instructions") { Padding = new Padding(8) };
        var news = new TabPage("What's new") { Padding = new Padding(8) };
        tabs.TabPages.AddRange([about, help, news]);

        var content = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Top };
        content.Controls.Add(new Label { Text = "DiRT 1 VR", AutoSize = true, Font = new Font(Font.FontFamily, 18, FontStyle.Bold) });
        content.Controls.Add(new Label
        {
            Text = $"Version {Updates.CurrentVersion}" + (Updates.Commit.Length > 0 ? $" (commit {Updates.Commit})" : ""), AutoSize = true,
            Margin = new Padding(0, 4, 0, 8),
        });
        content.Controls.Add(new Label
        {
            Text = "Colin McRae: DiRT (2007) in a VR headset through OpenXR: menus on a flat virtual screen, the race in 3D " +
                   "from the cockpit with head tracking, the race HUD on its own panel, and an in-game VR settings panel.",
            AutoSize = true, MaximumSize = new Size(680, 0), Margin = new Padding(0, 0, 0, 12),
        });
        var links = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        void Link(string text, string target)
        {
            var button = new Button { Text = text, AutoSize = true };
            button.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { MessageBox.Show(this, error.Message, Text); }
            };
            links.Controls.Add(button);
        }
        Link("GitHub", Updates.Repository);
        Link("Report an issue", Updates.Repository + "/issues");
        Link("Releases", Updates.Repository + "/releases");
        var readme = Path.Combine(AppContext.BaseDirectory, "README.md");
        if (File.Exists(readme)) Link("Open README", readme);
        content.Controls.Add(links);
        about.Controls.Add(content);

        help.Controls.Add(ReadOnlyText(Instructions));
        var changes = ReadOnlyText(Changelog.Read() ?? "The CHANGELOG is not next to the launcher.");
        changes.Font = new Font("Segoe UI", 10f);
        news.Controls.Add(changes);
        tabs.SelectedIndex = Math.Clamp(tab, 0, 2);

        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        footer.Controls.Add(close);
        CancelButton = close;
        Controls.Add(tabs);
        Controls.Add(footer);
    }

    private static TextBox ReadOnlyText(string text) => new()
    {
        Text = text, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
        BackColor = SystemColors.Window, Font = new Font(FontFamily.GenericMonospace, 9.5f), WordWrap = true,
    };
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
