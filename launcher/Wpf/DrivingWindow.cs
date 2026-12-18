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
    // Live input: the chosen device's axes, buttons and hats; rows whose bound control is in use
    // light up; devices plugged in or out are picked up (as GRID2VR's live input window).
    private readonly DrivingLive live = new();
    private readonly Dictionary<string, Border> highlights = [];
    private readonly StackPanel liveBody = new() { Width = 330 };
    private readonly TextBlock liveTitle = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold };
    private readonly TextBlock liveState = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) };
    private readonly TextBlock liveButtons = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock liveHats = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock feedbackNote = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button test = new() { Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DispatcherTimer feedbackTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<(int Index, AxisBar Bar, TextBlock Value)> liveAxes = [];
    private Grid? liveAxesGrid;
    private DrivingInput.Device? playing;
    private bool rebuilding;
    private int ticks;

    public DrivingWindow(DrivingControls current)
    {
        controls = new DrivingControls { Enabled = current.Enabled, WheelRotation = current.WheelRotation, Bindings = [.. current.Bindings] };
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
        var refresh = new Button { Content = "Refresh devices", Margin = new Thickness(10, 0, 0, 0) };
        refresh.Click += (_, _) => Reopen("Devices refreshed.");
        deviceRow.Children.Add(refresh);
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
            var highlight = new Border { Opacity = .22, Visibility = Visibility.Hidden, CornerRadius = new CornerRadius(2) };
            highlight.SetResourceReference(Border.BackgroundProperty, "Red");
            Grid.SetRow(highlight, row);
            Grid.SetColumnSpan(highlight, 2);
            grid.Children.Add(highlight);
            highlights[action] = highlight;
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
        var liveRule = new System.Windows.Shapes.Rectangle { Width = 2, Margin = new Thickness(18, 4, 18, 4) };
        liveRule.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Rule");
        liveBody.Children.Add(new TextBlock { Text = "LIVE INPUT", FontFamily = (System.Windows.Media.FontFamily)FindResource("Display"), FontSize = 18, Margin = new Thickness(0, 0, 0, 4) });
        liveBody.Children.Add(liveTitle);
        liveState.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        liveBody.Children.Add(liveState);
        var columns = new StackPanel { Orientation = Orientation.Horizontal };
        columns.Children.Add(grid);
        columns.Children.Add(liveRule);
        columns.Children.Add(liveBody);
        body.Children.Add(columns);
        body.Children.Add(ExtrasRow());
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
        device.SelectionChanged += (_, _) => { if (rebuilding) return; Stop(); StopFeedback(); BuildLive(); ShowBindings(); };
        test.Click += (_, _) => TestFeedback();
        feedbackTimer.Tick += (_, _) => StopFeedback();
        feedbackNote.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        enabled.IsChecked = controls.Enabled;
        PreviewKeyDown += OnKey;
        SourceInitialized += (_, _) => Open();
        Closed += (_, _) => { poll.Stop(); StopFeedback(); input?.Dispose(); };
    }

    public DrivingControls Result => controls;

    // Wheel rotation (the steering saturation from your wheel's rotation and the one wanted in DiRT)
    // and named sets of bindings, as the sibling mods.
    private readonly TextBox wheelDegrees = new() { Width = 60, Margin = new Thickness(6, 0, 4, 0) };
    private readonly TextBox gameDegrees = new() { Width = 60, Margin = new Thickness(6, 0, 4, 0) };
    private readonly ComboBox sets = new() { MinWidth = 180, Margin = new Thickness(6, 0, 6, 0) };

    private StackPanel ExtrasRow()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var rotation = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetName(wheelDegrees, "Your wheel's rotation in degrees");
        System.Windows.Automation.AutomationProperties.SetName(gameDegrees, "Steering rotation in DiRT in degrees");
        var apply = new Button { Content = "Apply rotation", Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Sets Steer Left and Steer Right's saturation so DiRT reaches full lock at the rotation you want. Use your wheel's rotation as set in its software (Fanatec: the SEN value)." };
        rotation.Children.Add(new TextBlock { Text = "Wheel rotation: your wheel", VerticalAlignment = VerticalAlignment.Center });
        rotation.Children.Add(wheelDegrees);
        rotation.Children.Add(new TextBlock { Text = "°, in DiRT", VerticalAlignment = VerticalAlignment.Center });
        rotation.Children.Add(gameDegrees);
        rotation.Children.Add(new TextBlock { Text = "°", VerticalAlignment = VerticalAlignment.Center });
        rotation.Children.Add(apply);
        panel.Children.Add(rotation);
        apply.Click += (_, _) =>
        {
            Stop();
            try
            {
                if (!int.TryParse(wheelDegrees.Text, out var wheel) || !int.TryParse(gameDegrees.Text, out var game)) throw new IOException("Type both rotations in degrees.");
                controls.ApplyWheelRotation(wheel, game);
                ShowBindings($"Steering reaches full lock at {game}° of your {wheel}° wheel (saturation {(decimal)game / wheel:P0}).");
            }
            catch (IOException error) { ShowBindings(error.Message); }
        };

        var setRow = new StackPanel { Orientation = Orientation.Horizontal };
        System.Windows.Automation.AutomationProperties.SetName(sets, "Saved sets");
        var load = new Button { Content = "Load" };
        var saveAs = new Button { Content = "Save as…", Margin = new Thickness(6, 0, 0, 0) };
        var delete = new Button { Content = "Delete", Margin = new Thickness(6, 0, 0, 0) };
        setRow.Children.Add(new TextBlock { Text = "Saved sets", VerticalAlignment = VerticalAlignment.Center });
        setRow.Children.Add(sets);
        setRow.Children.Add(load);
        setRow.Children.Add(saveAs);
        setRow.Children.Add(delete);
        panel.Children.Add(setRow);
        load.Click += (_, _) =>
        {
            Stop();
            if (sets.SelectedItem is not string name || DrivingControls.LoadSet(name) is not { } set) return;
            controls.Bindings = [.. set.Bindings];
            controls.WheelRotation = set.WheelRotation;
            enabled.IsChecked = set.Enabled || set.Bindings.Count > 0;
            ShowRotation();
            ShowBindings($"\"{name}\" loaded. Save keeps it for the next launch.");
        };
        saveAs.Click += (_, _) =>
        {
            Stop();
            if (Ask.Text(this, "A name for these driving controls", sets.SelectedItem as string ?? "") is not { } name) return;
            try
            {
                controls.Enabled = enabled.IsChecked == true;
                controls.SaveSet(name);
                FillSets(name);
                ShowBindings($"Saved as \"{name}\".");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { ShowBindings(error.Message); }
        };
        delete.Click += (_, _) =>
        {
            if (sets.SelectedItem is not string name || !Ask.Show(this, $"Delete the saved set \"{name}\"?", "Delete", "Keep")) return;
            try { DrivingControls.DeleteSet(name); FillSets(null); ShowBindings($"\"{name}\" deleted."); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { ShowBindings(error.Message); }
        };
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
        wheelDegrees.Text = wheel.ToString(System.Globalization.CultureInfo.CurrentCulture);
        gameDegrees.Text = (steering is null ? wheel : (int)Math.Round(steering.Max(b => b.Saturation) * wheel)).ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    private sealed record DeviceChoice(DrivingInput.Device? Device)
    {
        public override string ToString() => Device?.Name ?? "Keyboard";
    }

    private void Open()
    {
        string? problem = null;
        try
        {
            input = new DrivingInput(new WindowInteropHelper(this).Handle);
        }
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

    // What the dialog shows now (its "Bind with" list and status line), for --driving-dialog.
    public IEnumerable<string> Report() =>
        device.Items.Cast<object>().Select(item => "device: " + item).Append("status: " + status.Text);

    // The "Bind with" list, choosing the device with this id (or the keyboard).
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

    // Devices plugged in or out (or Refresh devices): a new capture, the same device chosen if it is still there.
    private void Reopen(string? message = null)
    {
        Stop();
        StopFeedback();
        var keep = Selected?.Id;
        input?.Dispose();
        input = null;
        try { input = new DrivingInput(new WindowInteropHelper(this).Handle); }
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
        while (liveBody.Children.Count > 3) liveBody.Children.RemoveAt(3);
        liveAxes.Clear();
        liveAxesGrid = null;
        if (Selected is not { } d)
        {
            liveTitle.Text = "Keyboard";
            liveState.Text = "Hold a bound key: its action lights up on the left.";
            return;
        }
        liveTitle.Text = d.Name;
        var axes = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        axes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        axes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        axes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        var names = DrivingInput.AxisNames(d);
        var row = 0;
        for (var i = 0; i < 8; ++i)
        {
            if (names[i].Length == 0) continue;
            axes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = names[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 6, 2) };
            var bar = new AxisBar(d.Xbox && i >= 4) { Height = 14, Margin = new Thickness(0, 3, 6, 3) };
            var value = new TextBlock { Text = "—", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            foreach (var (element, column) in new (UIElement, int)[] { (label, 0), (bar, 1), (value, 2) })
            {
                Grid.SetRow(element, row);
                Grid.SetColumn(element, column);
                axes.Children.Add(element);
            }
            liveAxes.Add((i, bar, value));
            ++row;
        }
        liveAxesGrid = axes;
        liveBody.Children.Add(axes);
        liveBody.Children.Add(Line(d.Xbox ? "Buttons" : "Buttons (from 0)", liveButtons));
        if (!d.Xbox) liveBody.Children.Add(Line("Hats", liveHats));
        test.Content = d.Xbox ? "Test rumble" : "Test force feedback";
        test.IsEnabled = input?.FeedbackAvailable == true;
        liveBody.Children.Add(test);
        feedbackNote.Text = "";
        liveBody.Children.Add(feedbackNote);
        UpdateLive();
    }

    private static StackPanel Line(string name, TextBlock value)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        line.Children.Add(new TextBlock { Text = name + ": ", FontWeight = FontWeights.Bold });
        value.MaxWidth = 240;
        (value.Parent as Panel)?.Children.Remove(value); // from the previous device's line
        line.Children.Add(value);
        return line;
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
        var active = live.ActiveActions(input, controls.Bindings, IsActive);
        foreach (var (action, highlight) in highlights) highlight.Visibility = active.Contains(action) ? Visibility.Visible : Visibility.Hidden;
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
        if (capture is not null && input is not null && Selected is { } d)
        {
            capture.Update(input.Read(d), Environment.TickCount64);
            if (capture.Completed is { } binding) Captured(binding);
        }
        if (++ticks % 3 == 0) UpdateLive();
        if (capture is null && capturing is null && wizard is null && live.DevicesChanged(input)) Reopen();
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

// An axis as a bar: from the middle for sticks and wheels, from the left for triggers (positive).
internal sealed class AxisBar(bool positive) : FrameworkElement
{
    private float value;
    private bool available;

    public void Set(float sample, bool on)
    {
        if (value == sample && available == on) return;
        value = sample;
        available = on;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size constraint) => new(double.IsInfinity(constraint.Width) ? 160 : constraint.Width, 14);

    protected override void OnRender(System.Windows.Media.DrawingContext context)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 4 || height < 4) return;
        var field = TryFindResource("Field") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.White;
        var rule = TryFindResource("Rule") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Gray;
        var red = TryFindResource("Red") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Red;
        var pen = new System.Windows.Media.Pen(rule, 1);
        context.DrawRectangle(field, pen, new Rect(.5, .5, width - 1, height - 1));
        var origin = positive ? 1 : width / 2;
        if (!positive) context.DrawLine(pen, new Point(origin, 1), new Point(origin, height - 1));
        if (!available) return;
        var position = 1 + (positive ? Math.Max(0, value) : (value + 1) / 2) * (width - 2);
        var left = Math.Min(origin, position);
        context.DrawRectangle(red, null, new Rect(left, 2, Math.Max(1, Math.Abs(position - origin)), height - 4));
    }
}
