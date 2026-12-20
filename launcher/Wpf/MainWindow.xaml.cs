using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DiRT1VR.Wpf;

internal sealed partial class MainWindow : LauncherWindow, ILauncherView
{
    private readonly MainViewModel model = new();

    private bool closeAfterSession;

    public MainWindow()
    {
        InitializeComponent();
        model.Attach(this);
        DataContext = model;
        SourceInitialized += (_, _) => RestoreSize();
        Loaded += async (_, _) =>
        {
            // The keyboard starts on the page tabs (arrows change the page), or on the game folder in the simple view.
            if (model.SimpleView) SimpleFolder.Focus();
            else (Pages.ItemContainerGenerator.ContainerFromIndex(Pages.SelectedIndex) as TabItem)?.Focus();
            // What's new, once after an update.
            var settings = model.Settings;
            if (settings.LastVersion is { } last && last != DiRT1VR.Updates.CurrentVersion && Changelog.Read() is not null) ShowAbout(2);
            if (settings.LastVersion != DiRT1VR.Updates.CurrentVersion)
            {
                settings.LastVersion = DiRT1VR.Updates.CurrentVersion;
                model.Save();
            }
            await model.Updates.Start();
        };
        Closing += (_, e) =>
        {
            // During a session the launcher stays (hidden) until DiRT exits and the game folder is
            // put back, then closes by itself.
            if (model.SessionRunning && !closeAfterSession)
            {
                e.Cancel = true;
                closeAfterSession = true;
                Hide();
                model.SessionEnded += () => Dispatcher.BeginInvoke(Close);
                return;
            }
            if (WindowState == WindowState.Normal)
            {
                // Kept in pixels, as the Classic launcher keeps them.
                var dpi = VisualTreeHelper.GetDpi(this);
                model.Settings.WindowWidth = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
                model.Settings.WindowHeight = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
            }
            model.Save();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F1) { e.Handled = true; ShowAbout(0); }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is >= Key.D1 and <= Key.D5 && !model.SimpleView)
            {
                e.Handled = true;
                Pages.SelectedIndex = e.Key - Key.D1;
                (Pages.ItemContainerGenerator.ContainerFromIndex(Pages.SelectedIndex) as TabItem)?.Focus();
            }
        };
    }

    private void RestoreSize()
    {
        var settings = model.Settings;
        var dpi = VisualTreeHelper.GetDpi(this);
        if (settings.WindowWidth >= 560) Width = settings.WindowWidth / dpi.DpiScaleX;
        if (settings.WindowHeight >= 420) Height = settings.WindowHeight / dpi.DpiScaleY;
        // Not taller than the screen's work area.
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private void SeatsSelected(object sender, SelectionChangedEventArgs e) =>
        model.SelectedSeats = SeatList.SelectedItems.OfType<SeatPosition>().ToList();

    public bool Confirm(string question) => Ask.Show(this, question, "OK", "Cancel");
    public nint Handle => new System.Windows.Interop.WindowInteropHelper(this).Handle;
    public (string Name, ProfileStart Start)? AskNewGameProfile(string name, bool hasSave) => Ask.NewGameProfile(this, name, hasSave);
    public string? AskText(string question, string text) => Ask.Text(this, question, text);

    public string? OpenFile(string filter, string title, string? folder)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = title };
        if (folder is not null) dialog.InitialDirectory = folder;
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    public string? SaveFile(string filter, string name, string title)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = name, Title = title };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    public string? PickFolder(string? folder)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the DiRT folder (the one with DiRT.exe)" };
        if (Directory.Exists(folder)) dialog.InitialDirectory = folder;
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    public bool EditDrivingControls()
    {
        var window = new DrivingWindow(DrivingControls.Load()) { Owner = this };
        if (window.ShowDialog() != true) return false;
        try { window.Result.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { model.Status = "Driving controls not saved: " + error.Message; }
        return true;
    }

    public void ShowAbout(int tab) => new AboutWindow(tab) { Owner = this }.ShowDialog();

    public List<CleanupItem>? ChooseCleanup(CleanupPlan plan) => Ask.Cleanup(this, plan);
}
