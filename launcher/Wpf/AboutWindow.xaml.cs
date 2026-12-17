using System.Windows;
using System.Windows.Controls;

namespace DiRT1VR.Wpf;

// Help / About: the version and commit, links, the instructions (keys), and What's new (the
// CHANGELOG). Opened by Help / About (F1), and once after an update on What's new.
internal sealed partial class AboutWindow : LauncherWindow
{
    public AboutWindow(int tab)
    {
        InitializeComponent();
        Version.Text = $"Version {DiRT1VR.Updates.CurrentVersion}" + (DiRT1VR.Updates.Commit.Length > 0 ? $" (commit {DiRT1VR.Updates.Commit})" : "");
        Help.Text = HelpText.Instructions;
        News.Text = Changelog.Read() ?? "The CHANGELOG is not next to the launcher.";
        Link("GitHub", DiRT1VR.Updates.Repository);
        Link("Report an issue", DiRT1VR.Updates.Repository + "/issues");
        Link("Releases", DiRT1VR.Updates.Repository + "/releases");
        var readme = Path.Combine(AppContext.BaseDirectory, "README.md");
        if (File.Exists(readme)) Link("Open README", readme);
        Tabs.SelectedIndex = Math.Clamp(tab, 0, 2);
    }

    private void Link(string text, string target)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 8) };
        button.Click += (_, _) =>
        {
            try { LauncherState.OpenUrl(target); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { Ask.Show(this, error.Message, "OK", "Close"); }
        };
        Links.Children.Add(button);
    }
}
