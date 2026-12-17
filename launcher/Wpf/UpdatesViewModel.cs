using System.Net.Http;
using System.Windows.Input;

namespace DiRT1VR.Wpf;

// The Updates section: check at startup (optional), experimental releases (optional), check,
// download and install (SHA-256 checked by Core's Updates), release notes.
internal sealed class UpdatesViewModel : ObservableObject
{
    private readonly LauncherSettings settings;
    private readonly Func<string?> gameFolder;
    private readonly Action<string> mainStatus;
    private readonly HttpClient http = DiRT1VR.Updates.CreateClient();
    private CancellationTokenSource? operation;
    private AppRelease? release;
    private string status = "Looks for a newer release on GitHub. No account is needed; your settings are kept.";
    private int progress;
    private bool downloading;

    public UpdatesViewModel(LauncherSettings settings, Func<string?> gameFolder, Action<string> mainStatus)
    {
        this.settings = settings;
        this.gameFolder = gameFolder;
        this.mainStatus = mainStatus;
        CheckNow = new AsyncCommand(Check, () => operation is null);
        Install = new AsyncCommand(DownloadAndInstall, () => operation is null && release?.Installer is not null);
        Notes = new RelayCommand(() => { if (release is not null) LauncherState.OpenUrl(release.Page.AbsoluteUri); }, () => operation is null && release is not null);
        Cancel = new RelayCommand(() => operation?.Cancel(), () => operation is not null);
    }

    public string Version => $"DiRT 1 VR {DiRT1VR.Updates.CurrentVersion}";
    public string Status { get => status; private set => Set(ref status, value); }
    public int Progress { get => progress; private set => Set(ref progress, value); }
    public bool Downloading { get => downloading; private set => Set(ref downloading, value); }

    public bool AtStartup
    {
        get => settings.CheckUpdatesAtStartup;
        set { if (Set(settings.CheckUpdatesAtStartup, value, v => settings.CheckUpdatesAtStartup = v)) Remember(); }
    }

    public bool Experimental
    {
        get => settings.ExperimentalUpdates;
        set
        {
            if (!Set(settings.ExperimentalUpdates, value, v => settings.ExperimentalUpdates = v)) return;
            Remember();
            CheckNow.Execute(null);
        }
    }

    public ICommand CheckNow { get; }
    public ICommand Install { get; }
    public ICommand Notes { get; }
    public ICommand Cancel { get; }

    public async Task Start()
    {
        if (settings.CheckUpdatesAtStartup) await Check();
    }

    private void Remember()
    {
        try { settings.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Status = error.Message; }
    }

    private async Task Check()
    {
        if (operation is not null) return;
        operation = new();
        CommandManager.InvalidateRequerySuggested();
        Status = "Checking GitHub…";
        try
        {
            release = await new DiRT1VR.Updates(http).Check(settings.ExperimentalUpdates, operation.Token);
            Status = release is null ? $"You have the newest release ({DiRT1VR.Updates.CurrentVersion})."
                : release.Installer is null ? $"Update available: {release.Tag}. It has no verified installer: open Release notes."
                : $"Update available: {release.Tag}. Click Download and install.";
            if (release is not null) mainStatus($"DiRT 1 VR {release.Tag} is available: see Updates (Setup).");
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is HttpRequestException or IOException or System.Text.Json.JsonException)
        {
            Status = "Update check failed: " + error.Message;
        }
        finally
        {
            operation.Dispose();
            operation = null;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task DownloadAndInstall()
    {
        if (operation is not null || release?.Installer is not { } asset) return;
        operation = new();
        CommandManager.InvalidateRequerySuggested();
        Progress = 0;
        Downloading = true;
        Status = $"Downloading {release.Tag}…";
        try
        {
            var reporting = new Progress<int>(p => Progress = Math.Clamp(p, 0, 100));
            var token = operation.Token;
            var file = await Task.Run(() => new DiRT1VR.Updates(http).Download(asset, reporting, token), token);
            DiRT1VR.Updates.Install(file, asset, gameFolder());
            // The installer replaces the launcher: close it.
            System.Windows.Application.Current.Shutdown();
        }
        catch (OperationCanceledException) { Status = "Download cancelled."; }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Status = error.Message;
        }
        finally
        {
            operation.Dispose();
            operation = null;
            Downloading = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
