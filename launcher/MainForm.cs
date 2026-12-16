namespace DiRT1VR;

// The launcher window: the game folder, VR settings, Launch VR / Launch, and Restore original files.
internal sealed class MainForm : Form
{
    private readonly LauncherSettings settings = LauncherSettings.Load();
    private readonly TextBox folder = new() { Dock = DockStyle.Fill };
    private readonly Label build = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 6) };
    private readonly NumericUpDown eyePercent = new() { Minimum = 50, Maximum = 150, Increment = 5, Width = 80 };
    private readonly NumericUpDown screenDistance = new() { Minimum = 50, Maximum = 1000, Increment = 10, Width = 80 };
    private readonly NumericUpDown screenWidth = new() { Minimum = 50, Maximum = 1000, Increment = 10, Width = 80 };
    private readonly Button launchVr = new() { Text = "Launch VR", AutoSize = true };
    private readonly Button launchFlat = new() { Text = "Launch", AutoSize = true };
    private readonly Button restore = new() { Text = "Restore original files", AutoSize = true };
    private readonly Label status = new() { AutoSize = true, Padding = new Padding(0, 8, 0, 0) };

    public MainForm()
    {
        Text = $"DiRT 1 VR {typeof(MainForm).Assembly.GetName().Version?.ToString(3)}";
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(560, 0);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;

        var browse = new Button { Text = "Browse…", AutoSize = true };
        browse.Click += (_, _) => Browse();
        var folderRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.Controls.Add(folder, 0, 0);
        folderRow.Controls.Add(browse, 1, 0);

        var vr = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        void Row(string label, Control control)
        {
            vr.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 4, 8, 0) });
            vr.Controls.Add(control);
        }
        Row("VR resolution (%)", eyePercent);
        Row("Screen distance (cm)", screenDistance);
        Row("Screen width (cm)", screenWidth);
        var vrGroup = new GroupBox { Text = "VR", AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(8) };
        vrGroup.Controls.Add(vr);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 8, 0, 0) };
        buttons.Controls.AddRange([launchVr, launchFlat, restore]);
        launchVr.Click += async (_, _) => await Launch(vr: true);
        launchFlat.Click += async (_, _) => await Launch(vr: false);
        restore.Click += (_, _) => Restore();

        var layout = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(12),
        };
        layout.Controls.Add(new Label { Text = "DiRT folder (with DiRT.exe)", AutoSize = true });
        layout.Controls.Add(folderRow);
        layout.Controls.Add(build);
        layout.Controls.Add(vrGroup);
        layout.Controls.Add(buttons);
        layout.Controls.Add(status);
        layout.Layout += (_, _) => { foreach (Control c in new Control[] { folderRow, vrGroup }) c.Width = 520; };
        Controls.Add(layout);

        folder.Text = settings.GameFolder ?? GameInstall.Detect() ?? "";
        eyePercent.Value = Math.Clamp(settings.EyePercent, 50, 150);
        screenDistance.Value = Math.Clamp(settings.ScreenDistanceCm, 50, 1000);
        screenWidth.Value = Math.Clamp(settings.ScreenWidthCm, 50, 1000);
        folder.TextChanged += (_, _) => Check();
        Check();
    }

    private void Browse()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose the DiRT folder (the one with DiRT.exe)", UseDescriptionForTitle = true };
        if (Directory.Exists(folder.Text)) dialog.InitialDirectory = folder.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath;
    }

    private bool known;

    private void Check()
    {
        known = false;
        var game = folder.Text.Trim();
        if (!GameInstall.LooksLikeGame(game))
        {
            build.Text = "DiRT.exe is not in this folder.";
        }
        else
        {
            try
            {
                var name = GameInstall.KnownBuild(game, out _);
                known = name is not null;
                build.Text = known ? $"DiRT {name}: supported." : "This DiRT.exe is not a build DiRT 1 VR knows. It needs version 1.2.0.0 (patch 1.21). Launch works without VR.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                build.Text = "Cannot read DiRT.exe: " + error.Message;
            }
        }
        var game0 = GameInstall.LooksLikeGame(game);
        launchVr.Enabled = known;
        launchFlat.Enabled = game0;
        restore.Enabled = game0 && GameSession.Pending(game);
        if (restore.Enabled) status.Text = "An earlier session did not finish. Click Restore original files, or launch again (it restores first).";
    }

    private async Task Launch(bool vr)
    {
        settings.GameFolder = folder.Text.Trim();
        settings.EyePercent = (int)eyePercent.Value;
        settings.ScreenDistanceCm = (int)screenDistance.Value;
        settings.ScreenWidthCm = (int)screenWidth.Value;
        settings.Save();
        launchVr.Enabled = launchFlat.Enabled = restore.Enabled = false;
        var progress = new Progress<string>(text => status.Text = text);
        try
        {
            var request = new SessionRequest(settings.GameFolder, vr, settings.EyePercent, settings.ScreenDistanceCm, settings.ScreenWidthCm);
            await GameSession.RunAsync(request, progress);
            status.Text = "Finished. The original files are back.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            status.Text = error.Message;
        }
        finally
        {
            Check();
        }
    }

    private void Restore()
    {
        try
        {
            var game = folder.Text.Trim();
            status.Text = GameSession.Recover(game, out var kept)
                ? kept.Count == 0 ? "Restored the original files." : string.Join(" ", kept)
                : "Nothing to restore.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = error.Message;
        }
        Check();
    }
}
