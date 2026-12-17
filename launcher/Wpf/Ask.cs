using System.Windows;
using System.Windows.Controls;

namespace DiRT1VR.Wpf;

// A question in the launcher's look (instead of the system message box): Yes / No style buttons.
internal static class Ask
{
    public static bool Show(Window owner, string question, string yes, string no, string title = "DiRT 1 VR")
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
        body.Children.Add(new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap, FontSize = 15 });
        body.Children.Add(buttons);
        var page = new DockPanel();
        var rule = new System.Windows.Shapes.Rectangle { Height = 6 };
        rule.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Red");
        DockPanel.SetDock(rule, Dock.Top);
        page.Children.Add(rule);
        page.Children.Add(body);
        window.Content = page;
        window.Loaded += (_, _) => accept.Focus();
        return window.ShowDialog() == true;
    }
}
