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

    public DrivingControlsForm(DrivingControls current)
    {
        controls = new DrivingControls { Enabled = current.Enabled, Bindings = [.. current.Bindings] };
        Text = "Driving controls";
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
        Spanned(deviceRow);
        foreach (var action in DrivingControls.Actions)
        {
            layout.Controls.Add(new Label { Text = action, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 12, 0) });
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
        Spanned(status);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([wizardButton, xbox, save, cancel]);
        Spanned(buttons);
        Controls.Add(layout);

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
        device.SelectedIndexChanged += (_, _) => { Stop(); ShowBindings(); };
        enabled.Checked = controls.Enabled;
        FormClosed += (_, _) => { poll.Dispose(); input?.Dispose(); };
        if (Theme.On) { BackColor = Theme.Paper; Theme.Apply(this); save.Tag = "primary"; Theme.Apply(save); }
    }

    public DrivingControls Result => controls;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        device.Items.Add(new DeviceChoice(null));
        try
        {
            input = new DrivingInput(Handle);
            foreach (var d in input.Devices) device.Items.Add(new DeviceChoice(d));
        }
        catch (Exception error) when (error is IOException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            ShowBindings("Controllers can't be read here (" + error.Message + "); keys can still be bound.");
        }
        device.SelectedIndex = device.Items.Count > 1 ? 1 : 0; // a controller first, when there is one
        poll.Start();
        ShowBindings();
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
        if (capture is null || input is null || Selected is not { } d) return;
        capture.Update(input.Read(d), Environment.TickCount64);
        if (capture.Completed is { } binding) Captured(binding);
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
