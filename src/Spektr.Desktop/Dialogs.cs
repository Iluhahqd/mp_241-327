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

internal static class Dialogs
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
            {modifier}+E — открыть экспорт кода и PNG
            """));
        body.Children.Add(Paragraph("Выберите палитру или настройте угол и от 2 до 6 цветовых точек. Нажмите на образец рядом с HEX, чтобы открыть палитру цветов. Для применения числового значения нажмите Enter или перейдите в другое поле."));
        body.Children.Add(Paragraph("Пипетка показывает цвет в выбранной позиции от 0 до 100%. Нажмите на HEX, чтобы скопировать его. Под ним указан более контрастный цвет текста и его контраст по WCAG для этой позиции."));
        body.Children.Add(Heading("Командная строка"));
        body.Children.Add(CodeBox("""
            spektr presets
            spektr new demo.spektr.json --preset iris
            spektr sample demo.spektr.json --at 50
            spektr export demo.spektr.json --format css
            spektr --help
            """, 130));
        body.Children.Add(Paragraph("Из каталога репозитория команды также доступны через dotnet run --project src/Spektr.Cli --, после которого указываются параметры из примеров."));
        var dialog = NewWindow("Справка Спектра", 585);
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

    public static Task ShowExportAsync(Window owner, Gradient gradient)
    {
        var dialog = NewWindow("Экспорт градиента", 640);
        var format = new ComboBox { MinWidth = 180, ItemsSource = GradientExport.All.Select(exporter => exporter.Name).ToArray() };
        AutomationProperties.SetName(format, "Формат экспорта");
        var code = CodeBox("", 240);
        AutomationProperties.SetName(code, "Код градиента");
        var status = Paragraph("");
        status.Classes.Add("muted");

        IGradientExporter SelectedExporter() => GradientExport.All[Math.Max(0, format.SelectedIndex)];

        format.SelectionChanged += (_, _) =>
        {
            code.Text = SelectedExporter().Export(gradient);
            status.Text = "";
        };
        format.SelectedIndex = 0;

        var copy = Action("Скопировать код", primary: true);
        copy.Click += async (_, _) =>
        {
            if (dialog.Clipboard is null)
            {
                code.SelectAll();
                code.Focus();
                status.Text = "Буфер обмена недоступен. Код выделен для копирования.";
                return;
            }

            try
            {
                await dialog.Clipboard.SetTextAsync(code.Text);
                status.Text = "Код скопирован";
            }
            catch (Exception error) when (error is InvalidOperationException or IOException or NotSupportedException)
            {
                status.Text = "Не удалось скопировать код. Выделите и скопируйте его из поля.";
            }
        };

        var save = Action("Сохранить код…");
        save.Click += async (_, _) =>
        {
            save.IsEnabled = false;
            try
            {
                var exporter = SelectedExporter();
                var file = await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Сохранить код градиента",
                    SuggestedFileName = $"gradient.{exporter.Extension}",
                    DefaultExtension = exporter.Extension,
                    FileTypeChoices =
                    [
                        new FilePickerFileType(exporter.Name) { Patterns = [$"*.{exporter.Extension}"] }
                    ],
                    ShowOverwritePrompt = true
                });
                if (file is null)
                    return;

                if (file.TryGetLocalPath() is not { } path)
                {
                    status.Text = "Выберите локальную папку.";
                    return;
                }

                await AtomicFile.WriteTextAsync(path, exporter.Export(gradient) + "\n");
                status.Text = $"Код сохранён в «{Path.GetFileName(path)}»";
            }
            catch (Exception error) when (MainWindow.IsFileProblem(error))
            {
                status.Text = $"Не удалось сохранить код. {error.Message}";
            }
            finally
            {
                save.IsEnabled = true;
            }
        };

        var png = Action("PNG 1080×1920");
        png.Click += async (_, _) =>
        {
            try
            {
                var file = await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Сохранить фон телефона",
                    SuggestedFileName = "gradient.png",
                    DefaultExtension = "png",
                    FileTypeChoices = [new FilePickerFileType("PNG") { Patterns = ["*.png"] }],
                    ShowOverwritePrompt = true
                });
                if (file is null)
                    return;

                using var buffer = new MemoryStream();
                GradientImage.SavePng(gradient, buffer);
                buffer.Position = 0;
                await using var output = await file.OpenWriteAsync();
                if (output.CanSeek)
                    output.SetLength(0);
                await buffer.CopyToAsync(output);
                status.Text = $"Фон сохранён в «{file.Name}»";
            }
            catch (Exception error) when (MainWindow.IsFileProblem(error) || error is NotSupportedException)
            {
                status.Text = $"Не удалось сохранить PNG. {error.Message}";
            }
        };

        var close = Action("Закрыть");
        close.Click += (_, _) => dialog.Close();

        dialog.Content = new StackPanel
        {
            Spacing = 12,
            Children = { Heading("Экспорт градиента"), format, code, Actions(close, png, save, copy), status }
        };
        return dialog.ShowDialog(owner);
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
