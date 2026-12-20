using System.Windows;
using System.Windows.Controls;

namespace DiRT1VR.Wpf;

// A question in the launcher's look (instead of the system message box): Yes / No style buttons.
internal static class Ask
{
    public static bool Show(Window owner, string question, string yes, string no, string title = "DiRT 1 VR") =>
        Dialog(owner, title, yes, no, body => body.Children.Add(Question(question)), null);

    // A name: null when cancelled or left empty.
    public static string? Text(Window owner, string question, string text, string title = "DiRT 1 VR")
    {
        var box = new TextBox { Text = text, MinWidth = 380, Margin = new Thickness(0, 10, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Name");
        var ok = Dialog(owner, title, "OK", "Cancel", body => { body.Children.Add(Question(question)); body.Children.Add(box); }, box);
        return ok && box.Text.Trim().Length > 0 ? box.Text.Trim() : null;
    }

    // A new game profile: its name and what its save starts as.
    public static (string Name, ProfileStart Start)? NewGameProfile(Window owner, string name, bool hasSave)
    {
        var box = new TextBox { Text = name, MinWidth = 420, Margin = new Thickness(0, 6, 0, 12) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Profile name");
        var choices = new (ProfileStart Start, string Text)[]
        {
            (ProfileStart.EverythingUnlocked, LauncherState.StartUnlocked),
            (ProfileStart.CopyOfCurrent, LauncherState.StartCopy),
            (ProfileStart.NewCareer, LauncherState.StartNew),
        };
        var radios = choices.Select(c => new RadioButton
        {
            Content = c.Text, GroupName = "start", Margin = new Thickness(0, 3, 0, 3),
            IsEnabled = hasSave || c.Start == ProfileStart.NewCareer,
            IsChecked = hasSave ? c.Start == ProfileStart.EverythingUnlocked : c.Start == ProfileStart.NewCareer,
        }).ToList();
        var ok = Dialog(owner, "New game profile", "Make it", "Cancel", body =>
        {
            body.Children.Add(Question("Name"));
            body.Children.Add(box);
            body.Children.Add(Question("It starts as"));
            foreach (var radio in radios) body.Children.Add(radio);
            if (!hasSave) body.Children.Add(new TextBlock { Text = "DiRT has no save yet, so only a new career can be made.", Margin = new Thickness(0, 8, 0, 0), Opacity = 0.75 });
            body.Children.Add(new TextBlock
            {
                Text = "The profile is made beside DiRT's save; DiRT's save is not changed until you click Use.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Opacity = 0.75, MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left,
            });
        }, box);
        if (!ok || box.Text.Trim().Length == 0) return null;
        var picked = radios.FindIndex(r => r.IsChecked == true);
        return (box.Text.Trim(), choices[Math.Max(0, picked)].Start);
    }

    // Clean up: what DiRT 1 VR no longer needs, each with a tick; null when cancelled.
    public static List<CleanupItem>? Cleanup(Window owner, CleanupPlan plan)
    {
        var boxes = new List<(CheckBox Box, CleanupItem Item)>();
        var total = new TextBlock { Margin = new Thickness(0, 8, 0, 0), Opacity = 0.75 };
        void Count() => total.Text = LauncherState.CleanupTotal(boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Item));
        if (plan.Items.Count == 0)
        {
            Dialog(owner, "Clean up", "OK", "Close", body =>
            {
                body.Children.Add(Question(LauncherState.CleanupNothing));
                foreach (var note in plan.Notes) body.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, MaxWidth = 500, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.75 });
            }, null);
            return null;
        }
        var ok = Dialog(owner, "Clean up", "Move to Recycle Bin", "Cancel", body =>
        {
            body.Children.Add(Question(LauncherState.CleanupIntro));
            var list = new StackPanel();
            foreach (var item in plan.Items)
            {
                var box = new CheckBox
                {
                    IsChecked = item.Ticked, Margin = new Thickness(0, 4, 0, 4),
                    Content = new TextBlock { Text = $"{item.What} ({item.Size})\n{item.Path}", TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
                    ToolTip = item.Path,
                };
                System.Windows.Automation.AutomationProperties.SetName(box, item.What);
                box.Checked += (_, _) => Count();
                box.Unchecked += (_, _) => Count();
                boxes.Add((box, item));
                list.Children.Add(box);
            }
            body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0) });
            body.Children.Add(total);
            foreach (var note in plan.Notes) body.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, MaxWidth = 500, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.75 });
            Count();
        }, null);
        return ok ? boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Item).ToList() : null;
    }

    private static TextBlock Question(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 15, MaxWidth = 500, HorizontalAlignment = HorizontalAlignment.Left };

    private static bool Dialog(Window owner, string title, string yes, string no, Action<StackPanel> fill, Control? focus)
    {
        var window = new LauncherWindow
        {
            Owner = owner, Title = title, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, MaxWidth = 560,
        };
        var accept = new Button { Content = yes, IsDefault = true, MinWidth = 90, Style = (Style)Application.Current.FindResource("PrimarySmall") };
        var cancel = new Button { Content = no, IsCancel = true, MinWidth = 90, Margin = new Thickness(0) };
        accept.Click += (_, _) => window.DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(accept);
        buttons.Children.Add(cancel);
        var body = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        fill(body);
        body.Children.Add(buttons);
        var page = new DockPanel();
        var rule = new System.Windows.Shapes.Rectangle { Height = 6 };
        rule.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Red");
        DockPanel.SetDock(rule, Dock.Top);
        page.Children.Add(rule);
        page.Children.Add(body);
        window.Content = page;
        window.Loaded += (_, _) => { if (focus is TextBox text) { text.Focus(); text.SelectAll(); } else accept.Focus(); };
        return window.ShowDialog() == true;
    }
}
