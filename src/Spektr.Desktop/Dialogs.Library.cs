using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Spektr.Core;

namespace Spektr.Desktop;

internal static partial class Dialogs
{
    private static Window Panel(Window owner, string title, int width, int height, StackPanel body)
    {
        var dialog = NewWindow(title, Math.Min(owner.Bounds.Width, width));
        dialog.SizeToContent = SizeToContent.Manual;
        dialog.CanResize = true;
        dialog.MinWidth = 320;
        dialog.MinHeight = 190;
        dialog.Height = Math.Min(owner.Bounds.Height, height);
        dialog.Padding = default;
        body.Margin = new Thickness(18);
        dialog.Content = new ScrollViewer { Content = body };
        return dialog;
    }

    public static Task<string?> NameAsync(Window owner)
    {
        var body = new StackPanel { Spacing = 14 };
        var dialog = Panel(owner, "Сохранить шаблон", 406, 194, body);
        var input = new TextBox { Watermark = "Название", MaxLength = 42 };
        var save = Action("Сохранить", true);
        save.IsDefault = true;
        save.IsEnabled = false;
        input.TextChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
        save.Click += (_, _) => dialog.Close(input.Text?.Trim());
        body.Children.Add(Heading("Мои градиенты"));
        body.Children.Add(input);
        body.Children.Add(Actions(save));
        dialog.Opened += (_, _) => input.Focus();
        return dialog.ShowDialog<string?>(owner);
    }

    public static Task<Gradient?> HistoryAsync(Window owner, IReadOnlyList<Gradient> history)
    {
        var body = new StackPanel { Spacing = 6 };
        var dialog = Panel(owner, "История изменений", 425, 510, body);
        body.Children.Add(Heading("Вернуться к версии"));
        int n = history.Count;
        foreach (var g in history)
        {
            var button = Action("");
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 14, Children =
                {
                    new GradientSurface { Gradient = g, Width = 76, Height = 40 },
                    new TextBlock { Text = $"{n--}   {MainWindow.Kinds[(int)g.Shape.Kind]} · {g.Stops.Count} т.", VerticalAlignment = VerticalAlignment.Center }
                }
            };
            button.Click += (_, _) => dialog.Close(g);
            body.Children.Add(button);
        }
        return dialog.ShowDialog<Gradient?>(owner);
    }

    public static async Task<int> MoreAsync(Window owner, Button[] actions, string[] themes, ThemeChoice theme)
    {
        var body = new StackPanel { Spacing = 6 };
        var dialog = Panel(owner, "Команды", 350, 560, body);
        int index = 0;
        foreach (var label in actions.Select(a => ToolTip.GetTip(a)?.ToString()).Concat(themes))
        {
            if (index == actions.Length) body.Children.Add(Heading("Тема"));
            int number = index++;
            var button = Action(label ?? "");
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.IsEnabled = number >= actions.Length || actions[number].IsEnabled;
            button.Classes.Set("selected", number == actions.Length + (int)theme);
            button.Click += (_, _) => dialog.Close(number);
            body.Children.Add(button);
        }
        return await dialog.ShowDialog<int?>(owner) ?? -1;
    }
}
