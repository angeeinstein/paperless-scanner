using System.Windows;
using System.Windows.Controls;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal static class UiPrompt
{
    public static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var choices = buttons switch
        {
            MessageBoxButton.OKCancel => new[] { MessageBoxResult.OK, MessageBoxResult.Cancel },
            MessageBoxButton.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
            MessageBoxButton.YesNoCancel => new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel },
            _ => new[] { MessageBoxResult.OK },
        };
        var dialog = new Window
        {
            Owner = owner,
            Title = title,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Style = (Style)owner.FindResource(typeof(Window)),
        };
        var content = new StackPanel { Margin = new Thickness(24) };
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
        };
        MessageBoxResult result = choices[^1];
        foreach (var choice in choices)
        {
            var button = new Button
            {
                Content = T(choice == MessageBoxResult.OK ? "Ok" : choice.ToString()),
                IsDefault = choice == (defaultResult == MessageBoxResult.None ? choices[0] : defaultResult),
                IsCancel = choice == choices[^1],
                MinWidth = 72,
                Margin = new Thickness(8, 0, 0, 0),
            };
            button.Click += (_, _) =>
            {
                result = choice;
                dialog.Close();
            };
            actions.Children.Add(button);
        }
        content.Children.Add(actions);
        dialog.Content = content;
        dialog.ShowDialog();
        return result;
    }
}
