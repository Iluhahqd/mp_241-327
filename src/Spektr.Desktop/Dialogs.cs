using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Spektr.Core;

namespace Spektr.Desktop;

internal enum SaveDecision { Cancel, Discard, Save }

internal static partial class Dialogs
{
    public static Task ShowHelpAsync(Window owner)
    {
        var body = new StackPanel { Spacing = 11 };
        body.Children.Add(Heading("Управление"));
        var modifier = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl";
        body.Children.Add(Paragraph($"""
            F1 — открыть справку
            {modifier}+O — открыть файл
            {modifier}+S — сохранить состояние
            {modifier}+Shift+S — сохранить состояние в новый файл
            {modifier}+Z / {modifier}+Y — отменить / вернуть изменение
            {modifier}+E — экспортировать изображение, видео или код
            {modifier}+Shift+Z — повторить изменение
            Пробел — пуск и пауза · F11 — полный экран · Esc — выйти
            """));
        body.Children.Add(Paragraph("Выберите палитру или настройте угол и от 2 до 16 цветовых точек. Нажмите на образец рядом с HEX, чтобы открыть палитру цветов. Для применения числового значения нажмите Enter или перейдите в другое поле."));
        body.Children.Add(Paragraph("Пипетка показывает цвет в выбранной позиции от 0 до 100%. Нажмите на HEX, чтобы скопировать его. Под ним указан более контрастный цвет текста и его контраст по WCAG для этой позиции."));
        body.Children.Add(Paragraph("Тяните маркеры на холсте для изменения формы. Нажмите на шкалу или дважды на холст, чтобы добавить точку. Двойной щелчок по точке открывает её цвет, правая кнопка удаляет. Замок сохраняет цвет при случайной генерации."));
        body.Children.Add(Paragraph("В разделе «Из фото» нажмите на снимок для отбора цвета. В разделе «Анимация» выберите эффект и запустите его под шкалой. Остановка возвращает к исходной форме. В узком окне меню «Ещё» открывает команды и темы."));
        body.Children.Add(Heading("Командная строка"));
        body.Children.Add(CodeBox("""
            spektr presets
            spektr new demo.spektr.json --preset iris
            spektr sample demo.spektr.json --at 50
            spektr export demo.spektr.json --format css
            spektr --help
            """, 130));
        body.Children.Add(Paragraph("Из каталога репозитория команды также доступны через dotnet run --project src/Spektr.Cli --, после которого указываются параметры из примеров."));
        var dialog = NewWindow("Справка Спектра", Math.Min(owner.Bounds.Width, 585));
        var close = Action("Закрыть", primary: true);
        close.Click += (_, _) => dialog.Close();
        body.Children.Add(Actions(close));
        dialog.Content = new ScrollViewer { Content = body, MaxHeight = 515 };
        return dialog.ShowDialog(owner);
    }

    public static Task ShowMessageAsync(Window owner, string title, string message)
    {
        var dialog = NewWindow(title, 505);
        var close = Action("Закрыть", primary: true);
        close.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel { Spacing = 15, Children = { Paragraph(message), Actions(close) } };
        return dialog.ShowDialog(owner);
    }

    public static Task<SaveDecision> AskSaveAsync(Window owner)
    {
        var dialog = NewWindow("Сохранить изменения?", 480);
        var cancel = Action("Отмена");
        var discard = Action("Не сохранять");
        var save = Action("Сохранить", primary: true);
        cancel.Click += (_, _) => dialog.Close(SaveDecision.Cancel);
        discard.Click += (_, _) => dialog.Close(SaveDecision.Discard);
        save.Click += (_, _) => dialog.Close(SaveDecision.Save);
        dialog.Content = new StackPanel
        {
            Spacing = 18,
            Children =
            {
                Paragraph("У текущего градиента есть несохранённые изменения."),
                Actions(cancel, discard, save)
            }
        };
        return dialog.ShowDialog<SaveDecision>(owner);
    }

    private static Window NewWindow(string title, double width)
    {
        var window = new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Padding = new Thickness(22)
        };
        window.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
                window.Close();
        };
        return window;
    }

    private static Button Action(string text, bool primary = false)
    {
        var button = new Button { Content = text };
        if (primary)
            button.Classes.Add("primary");
        return button;
    }

    private static StackPanel Actions(params Button[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        foreach (var button in buttons)
            panel.Children.Add(button);
        return panel;
    }

    private static TextBlock Heading(string text) => new() { Text = text, Classes = { "section" } };
    private static TextBlock Paragraph(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private static TextBox CodeBox(string text, double height) => new()
    {
        Text = text,
        Height = height,
        AcceptsReturn = true,
        IsReadOnly = true,
        FontFamily = FontFamily.Parse("monospace"),
        FontSize = 13,
        TextWrapping = TextWrapping.NoWrap
    };
}
