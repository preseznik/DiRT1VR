using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace DiRT1VR.Wpf;

// The launcher's windows: the theme's window style (an implicit style does not reach subclasses).
internal class LauncherWindow : Window
{
    public LauncherWindow() => SetResourceReference(StyleProperty, typeof(LauncherWindow));
}

// A section: a heading that collapses its body, remembered in the settings by its title (as the
// other VR mods' launchers).
internal sealed class Section : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(Section), new(""));
    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(nameof(IsExpanded), typeof(bool), typeof(Section),
        new(true, (d, _) => ((Section)d).Remember()));
    private bool loading;

    public Section()
    {
        Loaded += (_, _) =>
        {
            if (DataContext is not MainViewModel model) return;
            loading = true;
            IsExpanded = !model.IsCollapsed(Title);
            loading = false;
        };
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public bool IsExpanded { get => (bool)GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }

    private void Remember()
    {
        if (!loading && IsLoaded && DataContext is MainViewModel model) model.SetCollapsed(Title, !IsExpanded);
    }
}

// A labelled row of a section.
internal sealed class Field : ContentControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(Field), new(""));
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
}

// A slider that shows its value with a unit ("100 %", "220 cm"). Arrows move it a step, Page Up/Down
// two; the mouse wheel is left to the page (WPF's slider does not take it).
internal sealed class UnitSlider : Slider
{
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(nameof(Unit), typeof(string), typeof(UnitSlider),
        new("", (d, _) => ((UnitSlider)d).ShowValue()));
    private static readonly DependencyPropertyKey ValueTextKey = DependencyProperty.RegisterReadOnly(nameof(ValueText), typeof(string), typeof(UnitSlider), new(""));
    public static readonly DependencyProperty ValueTextProperty = ValueTextKey.DependencyProperty;

    public UnitSlider()
    {
        ShowValue();
        ValueChanged += (_, _) => ShowValue();
    }

    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public string ValueText => (string)GetValue(ValueTextProperty);

    // The step: arrows and the ticks the thumb snaps to.
    public double Step
    {
        get => SmallChange;
        set { SmallChange = TickFrequency = value; LargeChange = value * 2; }
    }

    private void ShowValue()
    {
        var text = Math.Round(Value).ToString(CultureInfo.CurrentCulture) + (Unit.Length > 0 ? " " + Unit : "");
        SetValue(ValueTextKey, text);
        System.Windows.Automation.AutomationProperties.SetItemStatus(this, text);
    }
}

// A button that shows a shortcut and, clicked, takes the next key pressed (with Ctrl, Alt, Shift
// unless modifiers are not allowed). Esc cancels, Backspace sets none.
internal sealed class ShortcutBox : Button
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(Shortcut), typeof(ShortcutBox),
        new FrameworkPropertyMetadata(Shortcut.None, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((ShortcutBox)d).Show()));
    private bool capturing;

    public ShortcutBox()
    {
        SetResourceReference(StyleProperty, typeof(Button)); // the theme's button look (implicit styles skip subclasses)
        MinWidth = 180;
        Click += (_, _) => { capturing = true; Content = "Press a key… (Esc cancels, Backspace: none)"; };
        LostKeyboardFocus += (_, _) => Stop();
        PreviewKeyDown += OnKey;
        Show();
    }

    public bool Modifiers { get; set; } = true;
    public Shortcut Value { get => (Shortcut)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!capturing) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        if (key == Key.Escape) { Stop(); return; }
        var mods = Keyboard.Modifiers;
        Value = key == Key.Back ? Shortcut.None
            : new Shortcut(KeyInterop.VirtualKeyFromKey(key), Modifiers
                ? (mods.HasFlag(ModifierKeys.Control) ? 1 : 0) | (mods.HasFlag(ModifierKeys.Alt) ? 2 : 0) | (mods.HasFlag(ModifierKeys.Shift) ? 4 : 0) : 0);
        Stop();
    }

    private void Stop()
    {
        capturing = false;
        Show();
    }

    private void Show() => Content = Value.ToString();
}

// Section titles in capitals.
internal sealed class Upper : IValueConverter
{
    public static readonly Upper Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (value as string)?.ToUpperInvariant() ?? "";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

// true: collapsed, false: visible (the opposite of BooleanToVisibilityConverter).
internal sealed class HiddenWhen : IValueConverter
{
    public static readonly HiddenWhen Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

// true: visible, false: collapsed.
internal sealed class ShownWhen : IValueConverter
{
    public static readonly ShownWhen Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

// Text that is empty: collapsed.
internal sealed class ShownWithText : IValueConverter
{
    public static readonly ShownWithText Instance = new();
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
