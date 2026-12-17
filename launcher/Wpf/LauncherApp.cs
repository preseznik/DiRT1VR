using System.Windows;
using System.Windows.Media;

namespace DiRT1VR.Wpf;

// Starts the WPF launcher: the theme (or, in Windows high contrast, the system colours under the
// theme's names), then the window.
internal static class LauncherApp
{
    public static bool Shown { get; private set; } // the window opened (later errors are not a reason to switch looks)

    public static void Run()
    {
        var app = Create();
        var window = new MainWindow();
        window.ContentRendered += (_, _) => Shown = true;
        app.Run(window);
    }

    // The application with the theme (and high contrast followed), before its first window.
    public static Application Create()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/DiRT1VR;component/Wpf/Theme.xaml") });
        ApplyContrast(app);
        SystemParameters.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(SystemParameters.HighContrast)) ApplyContrast(app); };
        return app;
    }

    // High contrast: the theme's colour names get the system's colours (the styles use them
    // dynamically, so this changes the open windows too); back to the theme when it is turned off.
    private static void ApplyContrast(Application app)
    {
        var colours = new (string Key, Brush Brush)[]
        {
            ("Paper", SystemColors.WindowBrush), ("Ink", SystemColors.WindowTextBrush), ("Red", SystemColors.HighlightBrush),
            ("RedDark", SystemColors.HighlightBrush), ("OnRed", SystemColors.HighlightTextBrush), ("Field", SystemColors.WindowBrush),
            ("Bar", SystemColors.ControlBrush), ("OnBar", SystemColors.ControlTextBrush), ("BarHover", SystemColors.HighlightBrush),
            ("Hover", SystemColors.WindowBrush), ("Rule", SystemColors.GrayTextBrush), ("Muted", SystemColors.WindowTextBrush),
            ("Focus", SystemColors.HotTrackBrush), ("Stripes", SystemColors.ControlBrush),
        };
        foreach (var (key, brush) in colours)
        {
            if (SystemParameters.HighContrast) app.Resources[key] = brush;
            else app.Resources.Remove(key); // the theme dictionary's own again
        }
    }
}
