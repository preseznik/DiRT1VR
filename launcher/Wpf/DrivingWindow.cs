using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DiRT1VR.Wpf;

// Driving controls: bind wheel, pedals, shifter, controller or keys to DiRT's driving actions, one
// at a time or with the wizard. The capture is Core's (driving_input.dll): it never sends input to
// the game. Saved by the caller (driving-controls.json); used at the next launch.
internal sealed class DrivingWindow : LauncherWindow
{
    private const string KeyboardId = "keyboard";
    private readonly DrivingControls controls;
    private readonly CheckBox enabled = new() { Content = "Use these driving controls (they replace the game's for each action set here)" };
    private readonly ComboBox device = new() { MinWidth = 340 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Dictionary<string, TextBlock> shown = [];
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private DrivingInput? input;
    private string? capturing;
    private DrivingCapture? capture;
    private DrivingWizard? wizard;

    public DrivingWindow(DrivingControls current)
    {
        controls = new DrivingControls { Enabled = current.Enabled, Bindings = [.. current.Bindings] };
        Title = "Driving controls";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 12) };
        body.Children.Add(new TextBlock { Text = "DRIVING CONTROLS", FontFamily = (System.Windows.Media.FontFamily)FindResource("Display"), FontSize = 26, Margin = new Thickness(0, 0, 0, 8) });
        body.Children.Add(enabled);
        var deviceRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        deviceRow.Children.Add(new TextBlock { Text = "Bind with", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        deviceRow.Children.Add(device);
        System.Windows.Automation.AutomationProperties.SetName(device, "Bind with");
        body.Children.Add(deviceRow);
        var rule = new System.Windows.Shapes.Rectangle { Height = 3, Margin = new Thickness(0, 4, 0, 6) };
        rule.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Ink");
        body.Children.Add(rule);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var row = 0;
        foreach (var action in DrivingControls.Actions)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new TextBlock { Text = action, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 16, 3) };
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 12, 3) };
            shown[action] = label;
            var bind = new Button { Content = "Bind", Margin = new Thickness(0, 3, 8, 3) };
            System.Windows.Automation.AutomationProperties.SetName(bind, "Bind " + action);
            bind.Click += (_, _) => Begin(action);
            var clear = new Button { Content = "Clear", Margin = new Thickness(0, 3, 0, 3) };
            System.Windows.Automation.AutomationProperties.SetName(clear, "Clear " + action);
            clear.Click += (_, _) => { Stop(); controls.Bindings.RemoveAll(b => b.Action == action && b.DeviceId == DeviceId()); ShowBindings(); };
            foreach (var (element, column) in new (UIElement, int)[] { (name, 0), (label, 1), (bind, 2), (clear, 3) })
            {
                Grid.SetRow(element, row);
                Grid.SetColumn(element, column);
                grid.Children.Add(element);
            }
            ++row;
        }
        body.Children.Add(grid);
        body.Children.Add(status);

        var wizardButton = new Button { Content = "Set up with the wizard" };
        var xbox = new Button { Content = "Xbox controller layout" };
        var save = new Button { Content = "Save", IsDefault = true, MinWidth = 90, Style = (Style)FindResource("PrimarySmall") };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(0) };
        var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(save, Dock.Right);
        buttons.Children.Add(wizardButton);
        buttons.Children.Add(xbox);
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        body.Children.Add(buttons);

        var page = new DockPanel();
        var top = new System.Windows.Shapes.Rectangle { Height = 8 };
        top.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Red");
        DockPanel.SetDock(top, Dock.Top);
        page.Children.Add(top);
        page.Children.Add(body);
        Content = page;

        wizardButton.Click += (_, _) => StartWizard();
        xbox.Click += (_, _) =>
        {
            Stop();
            foreach (var binding in DrivingControls.XboxPreset()) controls.Assign(binding);
            enabled.IsChecked = true;
            ShowBindings("The Xbox controller layout is set (first controller).");
        };
        save.Click += (_, _) => { controls.Enabled = enabled.IsChecked == true; DialogResult = true; };
        poll.Tick += (_, _) => Poll();
        device.SelectionChanged += (_, _) => { Stop(); ShowBindings(); };
        enabled.IsChecked = controls.Enabled;
        PreviewKeyDown += OnKey;
        SourceInitialized += (_, _) => Open();
        Closed += (_, _) => { poll.Stop(); input?.Dispose(); };
    }

    public DrivingControls Result => controls;

    private sealed record DeviceChoice(DrivingInput.Device? Device)
    {
        public override string ToString() => Device?.Name ?? "Keyboard";
    }

    private void Open()
    {
        device.Items.Add(new DeviceChoice(null));
        try
        {
            input = new DrivingInput(new WindowInteropHelper(this).Handle);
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

    private DrivingInput.Device? Selected => (device.SelectedItem as DeviceChoice)?.Device;
    private string DeviceId() => Selected?.Id ?? KeyboardId;

    private void ShowBindings(string? message = null)
    {
        foreach (var (action, label) in shown)
        {
            var bound = controls.Bindings.Where(b => b.Action == action).ToList();
            label.Text = bound.Count == 0 ? "the game's own" : string.Join("; ", bound.Select(DrivingInput.Description));
            label.SetResourceReference(ForegroundProperty, bound.Count == 0 ? "Muted" : "Ink");
            label.FontStyle = bound.Count == 0 ? FontStyles.Italic : FontStyles.Normal;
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
            if (Ask.Show(this, $"Bind {wizard.Batch.Summary} too?", "Yes", "No", "Driving controls")) wizard.Accept();
            else wizard.Skip();
        }
        if (wizard.Done)
        {
            foreach (var binding in wizard.Bindings) controls.Assign(binding);
            wizard = null;
            enabled.IsChecked = true;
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
        if (binding is not null) { controls.Assign(binding); enabled.IsChecked = true; }
        Stop();
        ShowBindings();
    }

    private void Poll()
    {
        if (capture is null || input is null || Selected is not { } d) return;
        capture.Update(input.Read(d), Environment.TickCount64);
        if (capture.Completed is { } binding) Captured(binding);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (capturing is null) return;
        e.Handled = true; // other keys do nothing while binding
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { Captured(null); return; }
        if (key == Key.Enter && wizard is not null) { wizard.Finish(); NextWizardStep(); return; }
        if (Selected is null && DrivingControls.KeyInput(KeyInterop.VirtualKeyFromKey(key), Keyboard.Modifiers != ModifierKeys.None) is { } input)
            Captured(new DrivingBinding { Action = capturing, DeviceId = KeyboardId, Device = "Keyboard", DeviceType = "keyboard", Input = input });
    }
}
