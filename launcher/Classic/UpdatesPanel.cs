using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Net.Http;

namespace DiRT1VR;

// The launcher's Updates section: check at startup (optional), Experimental releases (optional),
// Check for updates, Download and install, Release notes.
internal sealed class UpdatesPanel : TableLayoutPanel
{
    private readonly LauncherSettings settings;
    private readonly Func<string?> gameFolder;
    private readonly CheckBox startup = new() { Text = "Check for updates at startup", AutoSize = true };
    private readonly CheckBox experimental = new() { Text = "Include experimental releases", AutoSize = true };
    private readonly Label status = new() { AutoSize = true, Padding = new Padding(0, 4, 0, 4) };
    private readonly Button check = new() { Text = "Check for updates", AutoSize = true };
    private readonly Button install = new() { Text = "Download and install", AutoSize = true, Enabled = false };
    private readonly Button notes = new() { Text = "Release notes", AutoSize = true, Enabled = false };
    private readonly Button cancel = new() { Text = "Cancel", AutoSize = true, Visible = false };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Fill, Visible = false, Height = 14 };
    private readonly HttpClient http = Updates.CreateClient();
    private CancellationTokenSource? operation;
    private AppRelease? release;
    private bool loading;

    public UpdatesPanel(LauncherSettings settings, Func<string?> gameFolder, ToolTip tips)
    {
        this.settings = settings;
        this.gameFolder = gameFolder;
        ColumnCount = 1;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(0);
        Controls.Add(new Label { Text = $"DiRT 1 VR {Updates.CurrentVersion}", AutoSize = true });
        Controls.Add(startup);
        Controls.Add(experimental);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
        actions.Controls.AddRange([check, install, notes, cancel]);
        Controls.Add(actions);
        Controls.Add(progress);
        Controls.Add(status);
        status.Text = "Looks for a newer release on GitHub. No account is needed; your settings are kept.";
        tips.SetToolTip(startup, "Look for a newer release each time the launcher opens.");
        tips.SetToolTip(experimental, "Also offer pre-releases with the newest work (may have problems).");
        tips.SetToolTip(install, "Downloads the release's installer, checks it against the release's SHA-256 and starts it.");
        loading = true;
        startup.Checked = settings.CheckUpdatesAtStartup;
        experimental.Checked = settings.ExperimentalUpdates;
        loading = false;
        startup.CheckedChanged += (_, _) => Remember();
        experimental.CheckedChanged += async (_, _) =>
        {
            if (loading) return;
            Remember();
            await Check();
        };
        check.Click += async (_, _) => await Check();
        install.Click += async (_, _) => await DownloadAndInstall();
        cancel.Click += (_, _) => operation?.Cancel();
        notes.Click += (_, _) =>
        {
            if (release is not null) Process.Start(new ProcessStartInfo(release.Page.AbsoluteUri) { UseShellExecute = true });
        };
    }

    public event Action<AppRelease?>? UpdateFound;

    public async Task Start()
    {
        if (settings.CheckUpdatesAtStartup) await Check();
    }

    private void Remember()
    {
        if (loading) return;
        settings.CheckUpdatesAtStartup = startup.Checked;
        settings.ExperimentalUpdates = experimental.Checked;
        try { settings.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { status.Text = error.Message; }
    }

    private void Enable()
    {
        check.Enabled = experimental.Enabled = operation is null;
        notes.Enabled = operation is null && release is not null;
        install.Enabled = operation is null && release?.Installer is not null;
    }

    private async Task Check()
    {
        if (IsDisposed || operation is not null) return;
        operation = new();
        Enable();
        status.Text = "Checking GitHub…";
        try
        {
            release = await new Updates(http).Check(experimental.Checked, operation.Token);
            if (IsDisposed) return;
            status.Text = release is null ? $"You have the newest release ({Updates.CurrentVersion})."
                : release.Installer is null ? $"Update available: {release.Tag}. It has no verified installer: open Release notes."
                : $"Update available: {release.Tag}. Click Download and install.";
            UpdateFound?.Invoke(release);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is HttpRequestException or IOException or System.Text.Json.JsonException)
        {
            if (!IsDisposed) status.Text = "Update check failed: " + error.Message;
        }
        finally
        {
            operation.Dispose();
            operation = null;
            if (!IsDisposed) Enable();
        }
    }

    private async Task DownloadAndInstall()
    {
        if (operation is not null || release?.Installer is not { } asset) return;
        operation = new();
        Enable();
        progress.Value = 0;
        progress.Visible = cancel.Visible = true;
        status.Text = $"Downloading {release.Tag}…";
        try
        {
            var reporting = new Progress<int>(p => { if (!IsDisposed) progress.Value = Math.Clamp(p, 0, 100); });
            var token = operation.Token;
            var file = await Task.Run(() => new Updates(http).Download(asset, reporting, token), token);
            Updates.Install(file, asset, gameFolder());
            // The installer replaces the launcher: close it.
            Application.Exit();
        }
        catch (OperationCanceledException) { if (!IsDisposed) status.Text = "Download cancelled."; }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            if (!IsDisposed) status.Text = error.Message;
        }
        finally
        {
            operation.Dispose();
            operation = null;
            if (!IsDisposed)
            {
                progress.Visible = cancel.Visible = false;
                Enable();
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            operation?.Cancel();
            http.Dispose();
        }
        base.Dispose(disposing);
    }
}
