using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;

namespace DiRT1VR;

// Help / About: the version and commit, links, the instructions (keys), and What's new (the
// CHANGELOG's sections). Opened by the Help button, and once after an update on What's new.
internal sealed class AboutForm : Form
{
    public const string Instructions = HelpText.Instructions;

    public AboutForm(int tab = 0)
    {
        Text = "DiRT 1 VR — Help / About";
        Icon = Theme.AppIcon;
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
        content.Controls.Add(new PictureBox
        {
            Image = Theme.Wordmark, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(255, 40), AccessibleName = "DiRT 1 VR",
            AccessibleRole = AccessibleRole.Graphic, Tag = "keep",
        });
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
