using System.Drawing;
using System.Windows.Forms;
namespace DiRT1VR;

// The launcher's building blocks, as in the other VR mods' launchers: sections with a heading that
// collapses them (remembered in the settings), and sliders that show their value and only take the
// mouse wheel while they have the focus (the wheel scrolls the window otherwise).

// A section: a heading button ("▾ Title" / "▸ Title") above its body. Collapsing hides the body.
internal sealed class Section : TableLayoutPanel
{
    private readonly Button header = new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
        UseMnemonic = false, Margin = new Padding(0, 14, 0, 0), Tag = "section",
    };
    // The heading's rule: 3 px of ink under it, as the style's section titles.
    private readonly Panel rule = new() { Height = 3, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Tag = "painted" };
    private bool collapsed;

    public Section(string title, Control body)
    {
        Title = title;
        Body = body;
        ColumnCount = 1;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(0);
        header.FlatAppearance.BorderSize = 0;
        header.Font = Theme.On ? Theme.Body(11f, FontStyle.Bold) : new Font(header.Font, FontStyle.Bold);
        if (Theme.On)
        {
            header.BackColor = Theme.Paper;
            header.ForeColor = Theme.Ink;
            header.FlatAppearance.MouseOverBackColor = Theme.Hover;
            header.FlatAppearance.MouseDownBackColor = Theme.Light;
            header.FlatAppearance.BorderColor = Theme.Paper;
        }
        rule.BackColor = Theme.On ? Theme.Ink : SystemColors.ControlDark;
        header.AccessibleName = title;
        header.Click += (_, _) => Collapsed = !Collapsed;
        body.Margin = new Padding(4, 0, 0, 6);
        Controls.Add(header, 0, 0);
        Controls.Add(rule, 0, 1);
        Controls.Add(body, 0, 2);
        UpdateHeader();
    }

    public string Title { get; }
    public Control Body { get; }
    public event EventHandler? CollapsedChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Collapsed
    {
        get => collapsed;
        set
        {
            if (collapsed == value) return;
            collapsed = value;
            Body.Visible = !value;
            UpdateHeader();
            CollapsedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void UpdateHeader()
    {
        header.Text = (collapsed ? "▸  " : "▾  ") + Title.ToUpperInvariant();
        header.AccessibleDescription = collapsed ? "Collapsed section; press to expand" : "Expanded section; press to collapse";
    }
}

// A track bar that leaves the mouse wheel to the window unless it has the focus.
internal sealed class WheelGuardTrackBar : TrackBar
{
    private const int WM_MOUSEWHEEL = 0x020A;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEWHEEL && !Focused)
        {
            // To the nearest scrolling parent.
            for (var parent = Parent; parent is not null; parent = parent.Parent)
            {
                if (parent is ScrollableControl { AutoScroll: true })
                {
                    SendMessage(parent.Handle, WM_MOUSEWHEEL, m.WParam, m.LParam);
                    break;
                }
            }
            return;
        }
        base.WndProc(ref m);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}

// A slider with its value ("220 cm") beside it.
internal sealed class ValueSlider : TableLayoutPanel
{
    private readonly WheelGuardTrackBar bar = new() { TickStyle = TickStyle.None, Dock = DockStyle.Fill, AutoSize = false, Height = 30 };
    private readonly Label shown = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(4, 6, 0, 0), MinimumSize = new Size(70, 0) };
    private readonly string suffix;

    public ValueSlider(int minimum, int maximum, int step, string suffix)
    {
        this.suffix = suffix;
        ColumnCount = 2;
        RowCount = 1;
        AutoSize = true;
        Dock = DockStyle.Fill;
        Margin = new Padding(0);
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Minimum = minimum;
        bar.Maximum = maximum;
        bar.SmallChange = step;
        bar.LargeChange = step * 5;
        bar.ValueChanged += (_, _) =>
        {
            // Snap to the step (dragging moves by 1).
            var snapped = minimum + (int)Math.Round((bar.Value - minimum) / (double)step) * step;
            if (snapped != bar.Value && snapped <= maximum) { bar.Value = snapped; return; }
            ShowValue();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };
        Controls.Add(bar, 0, 0);
        Controls.Add(shown, 1, 0);
        ShowValue();
    }

    public event EventHandler? ValueChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => bar.Value;
        set => bar.Value = Math.Clamp(value, bar.Minimum, bar.Maximum);
    }

    public void SetToolTip(ToolTip tips, string text)
    {
        tips.SetToolTip(bar, text);
        tips.SetToolTip(shown, text);
    }

    private void ShowValue() => shown.Text = $"{bar.Value} {suffix}".TrimEnd();
}
