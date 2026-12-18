using System.Drawing;
using System.Windows.Forms;

namespace DiRT1VR;

// The Classic launcher's questions for game profiles: a new profile (name and what it starts as)
// and a new name. In the launcher's look; OK is the default button, Esc cancels.
internal static class GameProfileDialogs
{
    public static (string Name, ProfileStart Start)? NewProfile(IWin32Window owner, string name, bool hasSave)
    {
        var box = new TextBox { Text = name, Width = 460, Margin = new Padding(0, 3, 0, 12), AccessibleName = "Profile name" };
        var choices = new (ProfileStart Start, string Text)[]
        {
            (ProfileStart.EverythingUnlocked, LauncherState.StartUnlocked),
            (ProfileStart.CopyOfCurrent, LauncherState.StartCopy),
            (ProfileStart.NewCareer, LauncherState.StartNew),
        };
        var radios = choices.Select(c => new RadioButton
        {
            Text = c.Text, AutoSize = true, Margin = new Padding(0, 3, 0, 3),
            Enabled = hasSave || c.Start == ProfileStart.NewCareer,
            Checked = hasSave ? c.Start == ProfileStart.EverythingUnlocked : c.Start == ProfileStart.NewCareer,
        }).ToList();
        var controls = new List<Control> { Label("Name"), box, Label("It starts as") };
        controls.AddRange(radios);
        if (!hasSave) controls.Add(Note("DiRT has no save yet, so only a new career can be made."));
        controls.Add(Note("The profile is made beside DiRT's save; DiRT's save is not changed until you click Use this profile."));
        if (!Show(owner, "New game profile", "Make it", controls, box) || box.Text.Trim().Length == 0) return null;
        var picked = radios.FindIndex(r => r.Checked);
        return (box.Text.Trim(), choices[Math.Max(0, picked)].Start);
    }

    public static string? Text(IWin32Window owner, string question, string text)
    {
        var box = new TextBox { Text = text, Width = 420, Margin = new Padding(0, 6, 0, 0), AccessibleName = "Name" };
        return Show(owner, "DiRT 1 VR", "OK", [Label(question), box], box) && box.Text.Trim().Length > 0 ? box.Text.Trim() : null;
    }

    private static Label Label(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 6, 0, 0), MaximumSize = new Size(480, 0) };
    private static Label Note(string text) => new() { Text = text, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 8, 0, 0), MaximumSize = new Size(480, 0) };

    private static bool Show(IWin32Window owner, string title, string yes, List<Control> controls, TextBox focus)
    {
        using var form = new Form
        {
            Text = title, Icon = Theme.AppIcon, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Font = Theme.Body(), Padding = new Padding(18),
        };
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        stack.Controls.AddRange([.. controls]);
        var ok = new Button { Text = yes, AutoSize = true, DialogResult = DialogResult.OK, Tag = "primary" };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 0) };
        buttons.Controls.AddRange([cancel, ok]);
        stack.Controls.Add(buttons);
        form.Controls.Add(stack);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        Theme.Apply(form);
        form.Shown += (_, _) => { focus.Focus(); focus.SelectAll(); };
        return form.ShowDialog(owner) == DialogResult.OK;
    }
}
