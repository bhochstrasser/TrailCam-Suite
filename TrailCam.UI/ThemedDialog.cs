using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrailCam.UI;

/// <summary>Application-modal confirmation using the shared palette. No is the safe default.</summary>
public static class ThemedDialog
{
    public static MessageBoxResult Show(Window owner, string message, string title,
        MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        bool yesNo = buttons == MessageBoxButton.YesNo;
        var dialog = new Window
        {
            Title = title, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.Height,
            Width = Math.Min(600, Math.Max(360, SystemParameters.WorkArea.Width - 40)),
            MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height - 40)
        };
        var layout = new DockPanel { Margin = new Thickness(20), LastChildFill = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,18,0,0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);
        MessageBoxResult result = yesNo ? MessageBoxResult.No : MessageBoxResult.OK;
        Button Add(string text, MessageBoxResult answer, bool cancel = false)
        {
            var button = new Button { Content = text, MinWidth = 88, Margin = new Thickness(8,0,0,0),
                IsDefault = answer == defaultResult, IsCancel = cancel };
            button.Click += (_, _) => { result = answer; dialog.Close(); };
            actions.Children.Add(button);
            return button;
        }
        Button defaultButton;
        if (yesNo)
        {
            var yes = Add("Yes", MessageBoxResult.Yes);
            var no = Add("No", MessageBoxResult.No, true);
            defaultButton = defaultResult == MessageBoxResult.Yes ? yes : no;
        }
        else defaultButton = Add("OK", MessageBoxResult.OK, true);
        var messageText = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,4) };
        var scroller = new ScrollViewer { Content = messageText, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = Math.Max(120, SystemParameters.WorkArea.Height - 200) };
        layout.Children.Add(scroller);
        dialog.Content = layout;
        dialog.Loaded += (_, _) => defaultButton.Focus();
        dialog.ShowDialog();
        return result;
    }
}
