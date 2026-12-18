using System.Drawing;
using System.Windows.Forms;
namespace DiRT1VR;

// Driving controls: bind wheel, pedals, shifter, controller or keys to DiRT's driving actions,
// one at a time or with the wizard. Capture is the launcher's own (driving_input.dll, as GRID2VR's):
// it never sends input to the game. Saved to driving-controls.json; used at the next launch.
internal sealed class DrivingControlsForm : Form
{
    private const string KeyboardId = "keyboard";
    private readonly DrivingControls controls;
    private readonly CheckBox enabled = new() { Text = "Use these driving controls (they replace the game's for each action set here)", AutoSize = true };
    private readonly ComboBox device = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new Size(620, 0), Padding = new Padding(0, 6, 0, 6) };
    private readonly Dictionary<string, Label> shown = [];
    private readonly Button wizardButton = new() { Text = "Set up with the wizard", AutoSize = true };
    private readonly Button xbox = new() { Text = "Xbox controller layout", AutoSize = true };
    private readonly Button save = new() { Text = "Save", AutoSize = true, DialogResult = DialogResult.OK };
    private readonly Button cancel = new() { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
    private readonly System.Windows.Forms.Timer poll = new() { Interval = 20 };
    private DrivingInput? input;
    private string? capturing;          // the action being bound
    private DrivingCapture? capture;
    private DrivingWizard? wizard;
    // Live input: the chosen device's axes, buttons and hats; rows whose bound control is in use
    // light up; devices plugged in or out are picked up (as GRID2VR's live input window).
    private readonly DrivingLive live = new();
    private readonly Dictionary<string, Label> names = [];
    private readonly TableLayoutPanel liveBody = new() { AutoSize = true, ColumnCount = 3, Padding = new Padding(16, 12, 12, 12) };
    private readonly Label liveTitle = new() { AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont ?? DefaultFont, FontStyle.Bold) };
    private readonly Label liveState = new() { AutoSize = true, MaximumSize = new Size(330, 0) };
    private readonly Label liveButtons = new() { AutoSize = true, MaximumSize = new Size(240, 0) };
    private readonly Label liveHats = new() { AutoSize = true, MaximumSize = new Size(240, 0) };
    private readonly Label feedbackNote = new() { AutoSize = true, MaximumSize = new Size(330, 0) };
    private readonly Button test = new() { AutoSize = true };
    private readonly Button refresh = new() { Text = "Refresh devices", AutoSize = true };
    private readonly System.Windows.Forms.Timer feedbackTimer = new() { Interval = 1000 };
    private readonly List<(int Index, AxisMeter Bar, Label Value)> liveAxes = [];
    private DrivingInput.Device? playing;
    private bool rebuilding;
    private int ticks;

    public DrivingControlsForm(DrivingControls current)
    {
        controls = new DrivingControls { Enabled = current.Enabled, WheelRotation = current.WheelRotation, Bindings = [.. current.Bindings] };
        Text = "Driving controls";
        Icon = Theme.AppIcon;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        AcceptButton = save;
        CancelButton = cancel;
        Font = SystemFonts.MessageBoxFont ?? Font;

        var layout = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, Padding = new Padding(12), Dock = DockStyle.Fill };
        void Spanned(Control c) { layout.Controls.Add(c); layout.SetColumnSpan(c, 4); }
        Spanned(enabled);
        var deviceRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        deviceRow.Controls.Add(new Label { Text = "Bind with", AutoSize = true, Padding = new Padding(0, 6, 6, 0) });
        deviceRow.Controls.Add(device);
        deviceRow.Controls.Add(refresh);
        Spanned(deviceRow);
        foreach (var action in DrivingControls.Actions)
        {
            var name = new Label { Text = action, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(2, 6, 12, 2) };
            names[action] = name;
            layout.Controls.Add(name);
            var label = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 12, 0), MinimumSize = new Size(320, 0) };
            shown[action] = label;
            layout.Controls.Add(label);
            var bind = new Button { Text = "Bind", AutoSize = true };
            bind.Click += (_, _) => Begin(action);
            layout.Controls.Add(bind);
            var clear = new Button { Text = "Clear", AutoSize = true };
            clear.Click += (_, _) => { Stop(); controls.Bindings.RemoveAll(b => b.Action == action && b.DeviceId == DeviceId()); ShowBindings(); };
            layout.Controls.Add(clear);
        }
        Spanned(ExtrasRow());
        Spanned(status);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([wizardButton, xbox, save, cancel]);
        Spanned(buttons);
        var outer = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        layout.Dock = DockStyle.None;
        outer.Controls.Add(layout, 0, 0);
        outer.Controls.Add(liveBody, 1, 0);
        Controls.Add(outer);
        refresh.Click += (_, _) => Reopen("Devices refreshed.");
        test.Click += (_, _) => TestFeedback();
        feedbackTimer.Tick += (_, _) => StopFeedback();

        wizardButton.Click += (_, _) => StartWizard();
        xbox.Click += (_, _) =>
        {
            Stop();
            foreach (var binding in DrivingControls.XboxPreset()) controls.Assign(binding);
            enabled.Checked = true;
            ShowBindings("The Xbox controller layout is set (first controller).");
        };
        save.Click += (_, _) => controls.Enabled = enabled.Checked;
        poll.Tick += (_, _) => Poll();
        device.SelectedIndexChanged += (_, _) => { if (rebuilding) return; Stop(); StopFeedback(); BuildLive(); ShowBindings(); };
        enabled.Checked = controls.Enabled;
        FormClosed += (_, _) => { StopFeedback(); poll.Dispose(); feedbackTimer.Dispose(); input?.Dispose(); };
        if (Theme.On) { BackColor = Theme.Paper; Theme.Apply(this); save.Tag = "primary"; Theme.Apply(save); }
    }

    public DrivingControls Result => controls;

    // Wheel rotation (the steering saturation from your wheel's rotation and the one wanted in DiRT)
    // and named sets of bindings, as the sibling mods (the Modern look's DrivingWindow too).
    private readonly NumericUpDown wheelDegrees = new() { Minimum = DrivingControls.MinimumWheelRotation, Maximum = DrivingControls.MaximumWheelRotation, Width = 70, AccessibleName = "Your wheel's rotation in degrees" };
    private readonly NumericUpDown gameDegrees = new() { Minimum = DrivingControls.MinimumGameRotation, Maximum = DrivingControls.MaximumWheelRotation, Width = 70, AccessibleName = "Steering rotation in DiRT in degrees" };
    private readonly ComboBox sets = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, AccessibleName = "Saved sets" };

    private Control ExtrasRow()
    {
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
        var rotation = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        Label Text(string t) => new() { Text = t, AutoSize = true, Padding = new Padding(0, 6, 4, 0) };
        var apply = new Button { Text = "Apply rotation", AutoSize = true };
        new ToolTip().SetToolTip(apply, "Sets Steer Left and Steer Right's saturation so DiRT reaches full lock at the rotation you want. Use your wheel's rotation as set in its software (Fanatec: the SEN value).");
        rotation.Controls.AddRange([Text("Wheel rotation: your wheel"), wheelDegrees, Text("°, in DiRT"), gameDegrees, Text("°"), apply]);
        apply.Click += (_, _) =>
        {
            Stop();
            int wheel = (int)wheelDegrees.Value, game = (int)gameDegrees.Value;
            try
            {
                controls.ApplyWheelRotation(wheel, game);
                ShowBindings($"Steering reaches full lock at {game}° of your {wheel}° wheel (saturation {(decimal)game / wheel:P0}).");
            }
            catch (IOException error) { ShowBindings(error.Message); }
        };
        var setRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var load = new Button { Text = "Load", AutoSize = true };
        var saveAs = new Button { Text = "Save as…", AutoSize = true };
        var delete = new Button { Text = "Delete", AutoSize = true };
        setRow.Controls.AddRange([Text("Saved sets"), sets, load, saveAs, delete]);
        load.Click += (_, _) =>
        {
            Stop();
            if (sets.SelectedItem is not string name || DrivingControls.LoadSet(name) is not { } set) return;
            controls.Bindings = [.. set.Bindings];
            controls.WheelRotation = set.WheelRotation;
            enabled.Checked = set.Enabled || set.Bindings.Count > 0;
            ShowRotation();
            ShowBindings($"\"{name}\" loaded. Save keeps it for the next launch.");
        };
        saveAs.Click += (_, _) =>
        {
            Stop();
            if (GameProfileDialogs.Text(this, "A name for these driving controls", sets.SelectedItem as string ?? "") is not { } name) return;
            try
            {
                controls.Enabled = enabled.Checked;
                controls.SaveSet(name);
                FillSets(name);
                ShowBindings($"Saved as \"{name}\".");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { ShowBindings(error.Message); }
        };
        delete.Click += (_, _) =>
        {
            if (sets.SelectedItem is not string name
                || MessageBox.Show(this, $"Delete the saved set \"{name}\"?", "Driving controls", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { DrivingControls.DeleteSet(name); FillSets(null); ShowBindings($"\"{name}\" deleted."); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { ShowBindings(error.Message); }
        };
        panel.Controls.Add(rotation);
        panel.Controls.Add(setRow);
        FillSets(null);
        ShowRotation();
        return panel;
    }

    private void FillSets(string? select)
    {
        sets.Items.Clear();
        foreach (var name in DrivingControls.SetNames()) sets.Items.Add(name);
        sets.SelectedItem = select ?? (sets.Items.Count > 0 ? sets.Items[0] : null);
    }

    private void ShowRotation()
    {
        var steering = controls.SteeringWheel();
        var wheel = controls.WheelRotation > 0 ? controls.WheelRotation : DrivingControls.SuggestedWheelRotation(steering?[0].Device) is > 0 and var s ? s : 900;
        wheelDegrees.Value = Math.Clamp(wheel, DrivingControls.MinimumWheelRotation, DrivingControls.MaximumWheelRotation);
        var game = steering is null ? wheel : (int)Math.Round(steering.Max(b => b.Saturation) * wheel);
        gameDegrees.Value = Math.Clamp(game, DrivingControls.MinimumGameRotation, DrivingControls.MaximumWheelRotation);
    }

    // What the dialog shows now (its "Bind with" list and status line), for --driving-dialog.
    public IEnumerable<string> Report() =>
        device.Items.Cast<object>().Select(item => "device: " + item).Append("status: " + status.Text);

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        string? problem = null;
        try { input = new DrivingInput(Handle); }
        catch (Exception error) when (error is IOException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            problem = "Controllers can't be read here (" + error.Message + "); keys can still be bound.";
        }
        live.Reset(input);
        // A device the bindings use first, then any controller, then the keyboard.
        var used = controls.Bindings.Where(b => !b.Keyboard).Select(b => b.DeviceId).ToList();
        FillDevices(input?.Devices.FirstOrDefault(d => used.Contains(d.Id, StringComparer.OrdinalIgnoreCase))?.Id ?? input?.Devices.FirstOrDefault()?.Id);
        poll.Start();
        ShowBindings(problem);
    }

    private void FillDevices(string? select)
    {
        rebuilding = true;
        device.Items.Clear();
        device.Items.Add(new DeviceChoice(null));
        foreach (var d in input?.Devices ?? []) device.Items.Add(new DeviceChoice(d));
        var index = select is null ? -1 : device.Items.Cast<DeviceChoice>().ToList().FindIndex(c => c.Device?.Id == select);
        device.SelectedIndex = Math.Max(0, index);
        rebuilding = false;
        BuildLive();
    }

    private void Reopen(string? message = null)
    {
        Stop();
        StopFeedback();
        var keep = Selected?.Id;
        input?.Dispose();
        input = null;
        try { input = new DrivingInput(Handle); }
        catch (Exception error) when (error is IOException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            message = "Controllers can't be read here (" + error.Message + "); keys can still be bound.";
        }
        live.Reset(input);
        FillDevices(keep ?? input?.Devices.FirstOrDefault()?.Id);
        ShowBindings(message ?? $"Devices changed: {Math.Max(0, device.Items.Count - 1)} controller(s) connected.");
    }

    private void BuildLive()
    {
        liveBody.SuspendLayout();
        foreach (var control in liveBody.Controls.Cast<Control>().ToList())
        {
            liveBody.Controls.Remove(control);
            if (control is AxisMeter || control.Tag as string == "live") control.Dispose();
        }
        liveBody.RowStyles.Clear();
        liveAxes.Clear();
        void Spanned(Control c) { liveBody.Controls.Add(c); liveBody.SetColumnSpan(c, 3); }
        Spanned(new Label { Text = "Live input", AutoSize = true, Tag = "live", Font = new Font(SystemFonts.MessageBoxFont ?? DefaultFont, FontStyle.Bold) });
        Spanned(liveTitle);
        Spanned(liveState);
        if (Selected is not { } d)
        {
            liveTitle.Text = "Keyboard";
            liveState.Text = "Hold a bound key: its action lights up on the left.";
            liveBody.ResumeLayout(true);
            return;
        }
        liveTitle.Text = d.Name;
        var axisNames = DrivingInput.AxisNames(d);
        for (var i = 0; i < 8; ++i)
        {
            if (axisNames[i].Length == 0) continue;
            liveBody.Controls.Add(new Label { Text = axisNames[i], AutoSize = true, Anchor = AnchorStyles.Left, Tag = "live" });
            var bar = new AxisMeter(d.Xbox && i >= 4) { Width = 160, Height = 14, Margin = new Padding(3, 5, 3, 5) };
            liveBody.Controls.Add(bar);
            var value = new Label { Text = "—", AutoSize = true, Anchor = AnchorStyles.Right, Tag = "live" };
            liveBody.Controls.Add(value);
            liveAxes.Add((i, bar, value));
        }
        liveBody.Controls.Add(new Label { Text = d.Xbox ? "Buttons" : "Buttons (from 0)", AutoSize = true, Anchor = AnchorStyles.Left, Tag = "live" });
        liveBody.Controls.Add(liveButtons);
        liveBody.SetColumnSpan(liveButtons, 2);
        if (!d.Xbox)
        {
            liveBody.Controls.Add(new Label { Text = "Hats", AutoSize = true, Anchor = AnchorStyles.Left, Tag = "live" });
            liveBody.Controls.Add(liveHats);
            liveBody.SetColumnSpan(liveHats, 2);
        }
        test.Text = d.Xbox ? "Test rumble" : "Test force feedback";
        test.Enabled = input?.FeedbackAvailable == true;
        Spanned(test);
        feedbackNote.Text = "";
        Spanned(feedbackNote);
        if (Theme.On) Theme.Apply(liveBody);
        liveBody.ResumeLayout(true);
        UpdateLive();
    }

    private void UpdateLive()
    {
        if (input is not null && Selected is { } d)
        {
            var sample = live.Read(input, d);
            liveState.Text = sample.Connected != 0 ? "Connected. Move or press anything on it." : "Not connected (switch it on, or Refresh devices).";
            foreach (var (index, bar, value) in liveAxes)
            {
                var available = sample.Connected != 0 && (sample.Axes & (1u << index)) != 0 && float.IsFinite(sample.Values[index]);
                bar.Set(available ? Math.Clamp(sample.Values[index], -1, 1) : 0, available);
                value.Text = available ? Math.Clamp(sample.Values[index], -1, 1).ToString("+0%;−0%;0%", System.Globalization.CultureInfo.InvariantCulture) : "—";
            }
            liveButtons.Text = DrivingInput.ButtonsText(d, sample);
            liveHats.Text = DrivingInput.HatsText(sample);
        }
        var active = live.ActiveActions(input, controls.Bindings, ActiveForm == this);
        var lit = Theme.On ? Color.FromArgb(0xE6, 0xB4, 0xA6) : SystemColors.Highlight;
        foreach (var (action, name) in names)
        {
            var on = active.Contains(action);
            name.BackColor = on ? lit : Color.Transparent;
            if (!Theme.On) name.ForeColor = on ? SystemColors.HighlightText : SystemColors.ControlText;
        }
    }

    private void TestFeedback()
    {
        if (input is null || Selected is not { } d) return;
        StopFeedback();
        var result = input.Feedback(d, 1000);
        feedbackNote.Text = DrivingInput.FeedbackMessage(d, result, result < 0 ? input.FeedbackError() : null, input.FeedbackShapeResults());
        if (result == 1) { playing = d; feedbackTimer.Start(); }
    }

    private void StopFeedback()
    {
        feedbackTimer.Stop();
        if (playing is not null && input is not null) input.Feedback(playing, 0);
        playing = null;
    }

    private sealed record DeviceChoice(DrivingInput.Device? Device)
    {
        public override string ToString() => Device?.Name ?? "Keyboard";
    }

    private DrivingInput.Device? Selected => (device.SelectedItem as DeviceChoice)?.Device;
    private string DeviceId() => Selected?.Id ?? KeyboardId;

    private void ShowBindings(string? message = null)
    {
        foreach (var (action, label) in shown)
        {
            var bound = controls.Bindings.Where(b => b.Action == action).ToList();
            label.Text = bound.Count == 0 ? "the game's own" : string.Join("; ", bound.Select(DrivingInput.Description));
            label.ForeColor = bound.Count == 0 ? SystemColors.GrayText : SystemColors.ControlText;
        }
        var problems = controls.Problems();
        status.Text = message ?? (problems.Count > 0 ? string.Join(" ", problems)
            : "Bind sets one action on the device chosen above: move the axis or press the button (or key), then let go. Actions left as the game's own keep DiRT's bindings. Changes apply at the next launch, in VR and on the monitor.");
    }

    private void Begin(string action)
    {
        Stop();
        capturing = action;
        capture = Selected is { } d ? new DrivingCapture(d, action) : null;
        ShowBindings(Selected is null ? $"{action}: press the key (Esc stops)." : $"{action}: move or press it on {Selected.Name}, then let go (Esc stops).");
    }

    private void Stop()
    {
        capturing = null;
        capture = null;
        wizard = null;
    }

    private void StartWizard()
    {
        Stop();
        wizard = new DrivingWizard(DrivingControls.WizardBatches);
        NextWizardStep();
    }

    private void NextWizardStep()
    {
        if (wizard is null) return;
        if (wizard.Asking)
        {
            var batch = wizard.Batch;
            if (MessageBox.Show(this, $"Bind {batch.Summary} too?", "Driving controls", MessageBoxButtons.YesNo) == DialogResult.Yes) wizard.Accept();
            else wizard.Skip();
        }
        if (wizard.Done)
        {
            foreach (var binding in wizard.Bindings) controls.Assign(binding);
            wizard = null;
            enabled.Checked = true;
            ShowBindings("The wizard is done. Save keeps the bindings.");
            return;
        }
        var w = wizard;
        Begin(w.Action!);
        wizard = w;
        status.Text = $"Wizard ({w.Batch.Name}): {w.Action}. " + status.Text[(status.Text.IndexOf(':') + 2)..].Replace("(Esc stops)", "(Esc skips, Enter ends the wizard)");
    }

    private void Captured(DrivingBinding? binding)
    {
        if (wizard is { } w)
        {
            w.Record(binding);
            capturing = null;
            capture = null;
            NextWizardStep();
            return;
        }
        if (binding is not null) { controls.Assign(binding); enabled.Checked = true; }
        Stop();
        ShowBindings();
    }

    private void Poll()
    {
        if (capture is not null && input is not null && Selected is { } d)
        {
            capture.Update(input.Read(d), Environment.TickCount64);
            if (capture.Completed is { } binding) Captured(binding);
        }
        if (++ticks % 3 == 0) UpdateLive();
        if (capture is null && capturing is null && wizard is null && live.DevicesChanged(input)) Reopen();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (capturing is null) return base.ProcessCmdKey(ref msg, keyData);
        if (keyData == Keys.Escape) { Captured(null); return true; }
        if (keyData == Keys.Enter && wizard is not null) { wizard.Finish(); NextWizardStep(); return true; }
        if (Selected is null && DrivingControls.KeyInput((int)(keyData & Keys.KeyCode), (keyData & Keys.Modifiers) != 0) is { } key)
        {
            Captured(new DrivingBinding { Action = capturing, DeviceId = KeyboardId, Device = "Keyboard", DeviceType = "keyboard", Input = key });
            return true;
        }
        return true; // other keys do nothing while binding
    }
}

// An axis as a bar, painted from the current sample (a progress bar would lag): from the middle
// for sticks and wheels, from the left for triggers (positive). As GRID2VR's live input window.
internal sealed class AxisMeter : Control
{
    private readonly bool positive;
    private float value;
    private bool available;

    public AxisMeter(bool positive)
    {
        this.positive = positive;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    public void Set(float sample, bool on)
    {
        if (value == sample && available == on) return;
        value = sample;
        available = on;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var bounds = new Rectangle(0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        if (bounds.Width < 2 || bounds.Height < 2) return;
        using var background = new SolidBrush(Theme.On ? Theme.Light : SystemColors.ControlLight);
        using var line = new Pen(Theme.On ? Theme.Rule : SystemColors.ControlDark);
        e.Graphics.FillRectangle(background, bounds);
        e.Graphics.DrawRectangle(line, bounds);
        var origin = positive ? 1 : bounds.Width / 2;
        if (!positive) e.Graphics.DrawLine(line, origin, 1, origin, bounds.Height - 1);
        if (!available) return;
        var position = (int)Math.Round((positive ? Math.Max(0, value) : (value + 1) / 2) * (bounds.Width - 2)) + 1;
        using var fill = new SolidBrush(Theme.On ? Theme.Red : SystemColors.Highlight);
        e.Graphics.FillRectangle(fill, Math.Min(origin, position), 2, Math.Max(1, Math.Abs(position - origin)), Math.Max(1, bounds.Height - 3));
    }
}
