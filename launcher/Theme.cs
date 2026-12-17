using System.Drawing.Drawing2D;

namespace DiRT1VR;

// The launcher's look: Russian constructivist posters, after the "Constructivism" style of
// jbl2024/interfaces (MIT): cream paper, ink black, one red, heavy rules, diagonal bands, square
// corners and no shadows. Recreated here from its palette and rules (no assets copied); the type is
// Windows' own Impact (display) and Arial (body), as that style uses system fonts.
// Windows high contrast keeps the system colours: Apply then changes nothing.
internal static class Theme
{
    public static readonly Color Paper = Color.FromArgb(0xE9, 0xDF, 0xC7);
    public static readonly Color Ink = Color.FromArgb(0x20, 0x1E, 0x1A);
    public static readonly Color Red = Color.FromArgb(0xB7, 0x2B, 0x23);
    public static readonly Color Light = Color.FromArgb(0xF8, 0xEF, 0xD9);
    public static readonly Color Rule = Color.FromArgb(0x81, 0x77, 0x67);
    public static readonly Color Muted = Color.FromArgb(0x4F, 0x48, 0x3E);  // secondary text: 7.5:1 on paper
    public static readonly Color Hover = Color.FromArgb(0xDB, 0xCF, 0xB2);
    public static readonly Color RedDark = Color.FromArgb(0x93, 0x20, 0x1A);
    public static readonly Color InkHover = Color.FromArgb(0x3C, 0x38, 0x31);

    public static bool On => !SystemInformation.HighContrast;

    private static string? display;
    public static string DisplayFamily => display ??= FontFamily.Families.Any(f => f.Name == "Impact") ? "Impact"
        : FontFamily.Families.Any(f => f.Name == "Arial Black") ? "Arial Black" : FontFamily.GenericSansSerif.Name;
    public static Font Display(float points) => new(DisplayFamily, points, FontStyle.Regular, GraphicsUnit.Point);
    public static Font Body(float points = 10f, FontStyle style = FontStyle.Regular) => new("Arial", points, style, GraphicsUnit.Point);

    public static int Px(Control control, int value) => (int)Math.Round(value * control.DeviceDpi / 96.0);

    // Roles a control can take (Tag): "primary" (the red Launch VR), "on-ink" (a control on the ink
    // footer or tab bar), "keep" (left as it is).
    public static void Apply(Control root)
    {
        if (!On || root.Tag is "keep") return;
        var onInk = root.Tag is "on-ink" || root.Parent?.Tag is "ink-panel";
        switch (root)
        {
            case Button { Tag: "primary" } primary:
                Flat(primary, Red, Light, Red, RedDark, RedDark);
                break;
            case Button { Tag: "section" } or RadioButton { Tag: "tab" }:
                break; // Section and PageTabs style their own
            case Button button when onInk:
                Flat(button, Ink, Light, Light, InkHover, Red);
                break;
            case Button button:
                Flat(button, Paper, Ink, Ink, Hover, Light);
                break;
            case CheckBox or RadioButton when root is ButtonBase { Tag: not "tab" } box:
                box.BackColor = onInk ? Ink : Paper;
                box.ForeColor = onInk ? Light : Ink;
                break;
            case TextBox or ComboBox or NumericUpDown or ListBox:
                root.BackColor = Light;
                root.ForeColor = Ink;
                if (root is ComboBox combo) combo.FlatStyle = FlatStyle.Flat;
                if (root is TextBox { ReadOnly: false } text) text.BorderStyle = BorderStyle.FixedSingle;
                break;
            case Label label:
                label.BackColor = Color.Transparent;
                label.ForeColor = onInk ? Light : label.ForeColor == SystemColors.GrayText || label.ForeColor == Muted ? Muted : label.ForeColor == SystemColors.ControlText ? Ink : label.ForeColor;
                break;
            default:
                if (root.Tag is not ("ink-panel" or "painted")) { root.BackColor = onInk ? Ink : Paper; root.ForeColor = onInk ? Light : Ink; }
                break;
        }
        foreach (Control child in root.Controls) Apply(child);
    }

    private static void Flat(ButtonBase button, Color back, Color fore, Color border, Color hover, Color down)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = back;
        button.ForeColor = fore;
        button.FlatAppearance.BorderColor = button.Enabled ? border : Rule;
        button.FlatAppearance.BorderSize = 2;
        // A button that cannot be used now shows it in its frame too, not only in its grey text.
        button.EnabledChanged -= ShowEnabled;
        button.EnabledChanged += ShowEnabled;
        Borders.AddOrUpdate(button, border);
        button.FlatAppearance.MouseOverBackColor = hover;
        button.FlatAppearance.MouseDownBackColor = down;
        if (button.Padding == Padding.Empty) button.Padding = new Padding(8, 3, 8, 3);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ButtonBase, object> Borders = new();
    private static void ShowEnabled(object? sender, EventArgs e)
    {
        if (sender is ButtonBase button && Borders.TryGetValue(button, out var border))
            button.FlatAppearance.BorderColor = button.Enabled ? (Color)border : Rule;
    }

    // The footer's stripe: red bars at -50°, as on the style's poster footers.
    public static void Stripes(Graphics g, Rectangle area, int bar, int gap)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var red = new SolidBrush(Red);
        var state = g.Save();
        g.SetClip(area);
        var slant = (int)(area.Height / Math.Tan(50 * Math.PI / 180));
        for (var x = area.Left - slant; x < area.Right + slant; x += bar + gap)
            g.FillPolygon(red, [new Point(x, area.Bottom), new Point(x + bar, area.Bottom), new Point(x + bar + slant, area.Top), new Point(x + slant, area.Top)]);
        g.Restore(state);
    }
}

// The masthead: a red top rule, the name in heavy capitals, a red diagonal band with what this is,
// and an ink rule under it. Controls added to Tools sit at its right (Simple view, Help).
internal sealed class Masthead : Panel
{
    private readonly string title, kicker;
    public FlowLayoutPanel Tools { get; } = new() { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Right };

    public Masthead(string title, string kicker)
    {
        this.title = title;
        this.kicker = kicker;
        Tag = "painted";
        DoubleBuffered = true;
        ResizeRedraw = true;
        Dock = DockStyle.Top;
        Controls.Add(Tools);
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = title + ", " + kicker;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Height = Theme.Px(this, 92);
        Tools.Location = new Point(ClientSize.Width - Tools.Width - Theme.Px(this, 14), Theme.Px(this, 20));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var on = Theme.On;
        g.Clear(on ? Theme.Paper : SystemColors.Control);
        int P(int v) => Theme.Px(this, v);
        using var ink = new SolidBrush(on ? Theme.Ink : SystemColors.ControlText);
        using var red = new SolidBrush(on ? Theme.Red : SystemColors.Highlight);
        g.FillRectangle(red, 0, 0, Width, P(8));
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var big = Theme.Display(27);
        g.DrawString(title.ToUpperInvariant(), big, ink, P(16), P(11));
        // The band climbs to the right: lower at its left end, as the style's lead band.
        var top = P(54);
        var band = new[] { new Point(0, top + P(5)), new Point(Math.Min(Width, P(560)), top), new Point(Math.Min(Width, P(536)), top + P(30)), new Point(0, top + P(32)) };
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPolygon(red, band);
        g.SmoothingMode = SmoothingMode.None;
        using var small = Theme.Body(9.5f, FontStyle.Bold);
        TextRenderer.DrawText(g, kicker.ToUpperInvariant(), small, new Rectangle(P(18), top + P(4), P(520), P(26)),
            on ? Theme.Light : SystemColors.HighlightText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        g.FillRectangle(ink, 0, Height - P(4), Width, P(4));
    }
}

// The page tabs: numbered capitals on an ink bar; the current page is red. They are radio buttons:
// Tab reaches the current one, arrows move between them; Ctrl+1..5 and Ctrl+Tab work anywhere.
internal sealed class PageTabs : FlowLayoutPanel
{
    private readonly List<RadioButton> tabs = [];
    public event Action<int>? Selected;

    public PageTabs(IEnumerable<string> titles)
    {
        Tag = "ink-panel";
        Dock = DockStyle.Top;
        AutoSize = true;
        WrapContents = true;
        BackColor = Theme.On ? Theme.Ink : SystemColors.ControlDark;
        Padding = new Padding(10, 0, 10, 0);
        var number = 0;
        foreach (var title in titles)
        {
            var index = number++;
            var tab = new RadioButton
            {
                Appearance = Appearance.Button, AutoSize = true, Tag = "tab", Margin = new Padding(0), TextAlign = ContentAlignment.MiddleCenter,
                Text = $"{index + 1:00}  {title.ToUpperInvariant()}", Font = Theme.Body(10.5f, FontStyle.Bold), Padding = new Padding(10, 7, 10, 7),
                AccessibleName = title, AccessibleDescription = $"Page {index + 1} of the launcher (Ctrl+{index + 1})", UseMnemonic = false,
            };
            tab.CheckedChanged += (_, _) => { Style(tab); if (tab.Checked) Selected?.Invoke(index); };
            Style(tab);
            tabs.Add(tab);
            Controls.Add(tab);
        }
    }

    public int Count => tabs.Count;
    public int Current => tabs.FindIndex(t => t.Checked);
    public void Select(int index)
    {
        if (index >= 0 && index < tabs.Count) tabs[index].Checked = true;
    }
    public void FocusCurrent() { if (Current >= 0) tabs[Current].Focus(); }

    private static void Style(RadioButton tab)
    {
        if (!Theme.On) { tab.FlatStyle = FlatStyle.Standard; return; }
        tab.FlatStyle = FlatStyle.Flat;
        tab.UseVisualStyleBackColor = false;
        tab.FlatAppearance.BorderSize = 0;
        tab.BackColor = tab.Checked ? Theme.Red : Theme.Ink;
        tab.ForeColor = Theme.Light;
        tab.FlatAppearance.CheckedBackColor = Theme.Red;
        tab.FlatAppearance.MouseOverBackColor = tab.Checked ? Theme.Red : Theme.InkHover;
        tab.FlatAppearance.MouseDownBackColor = Theme.RedDark;
    }
}

// The footer: an ink slab with a strip of red diagonal bars along its top, the status line, and the
// actions with Launch VR last (the red one).
internal sealed class Footer : TableLayoutPanel
{
    public Footer(Control status, params Control[] actions)
    {
        Tag = "ink-panel";
        Dock = DockStyle.Bottom;
        AutoSize = true;
        ColumnCount = 2;
        DoubleBuffered = true;
        BackColor = Theme.On ? Theme.Ink : SystemColors.Control;
        Padding = new Padding(16, 14, 16, 12);
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        status.Dock = DockStyle.Fill;
        status.Margin = new Padding(0, 4, 12, 4);
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Tag = "ink-panel", BackColor = BackColor, Margin = new Padding(0), Anchor = AnchorStyles.Right };
        row.Controls.AddRange(actions);
        Controls.Add(status, 0, 0);
        Controls.Add(row, 1, 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Theme.On) Theme.Stripes(e.Graphics, new Rectangle(0, 0, Width, Theme.Px(this, 6)), Theme.Px(this, 6), Theme.Px(this, 5));
    }
}
