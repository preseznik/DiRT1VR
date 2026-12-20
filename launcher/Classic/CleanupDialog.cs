using System.Drawing;
using System.Windows.Forms;

namespace DiRT1VR;

// The Classic launcher's Clean up: what DiRT 1 VR no longer needs, each with a tick (Cleanup.cs);
// Move to Recycle Bin returns the ticked ones, Cancel null.
internal static class CleanupDialog
{
    public static List<CleanupItem>? Choose(IWin32Window owner, CleanupPlan plan)
    {
        using var form = new Form
        {
            Text = "Clean up", Icon = Theme.AppIcon, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Font = Theme.Body(), Padding = new Padding(18),
        };
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        var nothing = plan.Items.Count == 0;
        stack.Controls.Add(Text(nothing ? LauncherState.CleanupNothing : LauncherState.CleanupIntro, false));
        var boxes = new List<(CheckBox Box, CleanupItem Item)>();
        var total = Text("", true);
        void Count() => total.Text = LauncherState.CleanupTotal(boxes.Where(b => b.Box.Checked).Select(b => b.Item));
        if (!nothing)
        {
            var list = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Width = 540, Height = Math.Min(380, 20 + 58 * plan.Items.Count), Margin = new Padding(0, 10, 0, 0) };
            foreach (var item in plan.Items)
            {
                var box = new CheckBox
                {
                    Text = $"{item.What} ({item.Size})\n{item.Path}", Checked = item.Ticked, AutoSize = true, MaximumSize = new Size(500, 0),
                    Margin = new Padding(0, 4, 0, 4), AccessibleName = item.What,
                };
                box.CheckedChanged += (_, _) => Count();
                boxes.Add((box, item));
                list.Controls.Add(box);
            }
            stack.Controls.Add(list);
            stack.Controls.Add(total);
            Count();
        }
        foreach (var note in plan.Notes) stack.Controls.Add(Text(note, true));
        var ok = new Button { Text = nothing ? "OK" : "Move to Recycle Bin", AutoSize = true, DialogResult = DialogResult.OK, Tag = "primary" };
        var cancel = new Button { Text = nothing ? "Close" : "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 0) };
        buttons.Controls.AddRange([cancel, ok]);
        stack.Controls.Add(buttons);
        form.Controls.Add(stack);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        Theme.Apply(form);
        return form.ShowDialog(owner) == DialogResult.OK && !nothing ? boxes.Where(b => b.Box.Checked).Select(b => b.Item).ToList() : null;
    }

    private static Label Text(string text, bool muted) => new()
    {
        Text = text, AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(0, muted ? 8 : 0, 0, 0),
        ForeColor = muted ? Theme.Muted : SystemColors.ControlText,
    };
}
