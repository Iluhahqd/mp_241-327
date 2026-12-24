using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Spektr.Core;

namespace Spektr.Desktop;

public partial class MainWindow
{
    private async Task ImportPhotoAsync()
    {
        if (_fileOperation) return;
        _fileOperation = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Выберите фотографию",
                FileTypeFilter = [new("Изображения") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"] }]
            });
            if (files.Count == 0) return;
            StopPlayback();
            await using var stream = await files[0].OpenReadAsync();
            var gradient = await Dialogs.PhotoAsync(this, _session.Current, stream);
            if (gradient != null) SetGradient(gradient, "Применена палитра фотографии");
        }
        catch (Exception error) when (IsFileProblem(error) || error is NotSupportedException)
        {
            await Dialogs.ShowMessageAsync(this, "Не удалось открыть фото", error.Message);
        }
        finally { _fileOperation = false; }
    }
}

internal static partial class Dialogs
{
    public static async Task<Gradient?> PhotoAsync(Window owner, Gradient original, Stream input)
    {
        var body = new StackPanel { Spacing = 11 };
        var dialog = Panel(owner, "Палитра из фотографии", 834, 778, body);
        var message = Paragraph("Читаем фотографию…");
        var preview = new GradientSurface { Radius = 10, IsVisible = false };
        var image = new Image { Stretch = Stretch.Uniform, Cursor = new Cursor(StandardCursorType.Cross) };
        var comparison = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 10, Height = 226 };
        Grid.SetColumn(preview, 1);
        comparison.Children.Add(image);
        comparison.Children.Add(preview);
        var count = Choices(Enumerable.Range(2, 9).Select(i => $"{i}").ToArray(), 3);
        var type = Choices(MainWindow.Kinds, (int)original.Shape.Kind);
        var sort = Choices(["По доле", "По яркости", "По тону"]);
        var regenerate = Action("Повторить");
        var apply = Action("Применить", true);
        var close = Action("Отмена");
        var rows = new StackPanel { Spacing = 4 };
        var busy = new ProgressBar { IsIndeterminate = true, Height = 3 };
        var controls = new WrapPanel { Children = { count, sort, type, regenerate } };
        foreach (var c in controls.Children) c.Margin = new Thickness(0, 0, 6, 4);
        body.Children.Add(Heading("Фото и градиент"));
        body.Children.Add(comparison);
        body.Children.Add(controls);
        body.Children.Add(busy);
        body.Children.Add(message);
        body.Children.Add(Actions(close, apply));
        body.Children.Add(rows);
        using var lifetime = new CancellationTokenSource();
        CancellationTokenSource? pending = null;
        Photo? photo = null;
        Avalonia.Media.Imaging.WriteableBitmap? bitmap = null;
        List<PhotoColor> colors = [];
        int seed = 0;
        apply.IsEnabled = controls.IsEnabled = false;

        void Display()
        {
            rows.Children.Clear();
            var palette = colors.Select(p => p.Color).ToList();
            apply.IsEnabled = preview.IsVisible = colors.Count > 0;
            if (palette.Count == 0) return;
            if (palette.Count == 1) palette.Add(palette[0]);
            preview.Gradient = original.WithShape(original.Shape with { Kind = (GradientKind)type.SelectedIndex }).WithPalette(palette);
            message.Text = colors.Count == 1 ? "Один оттенок. Обе крайние точки получат этот цвет." :
                "Нажмите на фото, чтобы добавить цвет. Нажмите на HEX, чтобы скопировать его.";
            for (int i = 0; i < colors.Count; i++)
            {
                int index = i;
                var entry = colors[i];
                var row = new Grid { ColumnDefinitions = new("*,Auto,Auto,Auto,Auto,Auto"), ColumnSpacing = 4 };
                var swatch = new Border { Background = new SolidColorBrush(Color.FromUInt32((uint)entry.Color.Argb)), CornerRadius = new(7) };
                var code = Action(entry.Color.Hex);
                code.Padding = new(5);
                var percent = new TextBlock { Text = entry.Share < 0 ? "Вручную" : $"{entry.Share:P1}", Width = 62,
                    TextAlignment = TextAlignment.Center, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
                var up = Action("↑");
                var down = Action("↓");
                var remove = Action("×");
                ToolTip.SetTip(remove, "Исключить");
                up.IsEnabled = index > 0;
                down.IsEnabled = index < colors.Count - 1;
                remove.IsEnabled = colors.Count > 1;
                foreach (var button in new[] { up, down, remove }) button.Padding = new Thickness(7, 5);
                foreach (var c in new Control[] { swatch, code, percent, up, down, remove })
                {
                    Grid.SetColumn(c, row.Children.Count);
                    row.Children.Add(c);
                }
                code.Click += async (_, _) =>
                {
                    try { await dialog.Clipboard!.SetTextAsync(entry.Color.Hex); message.Text = $"Скопирован {entry.Color.Hex}"; }
                    catch (Exception e) { message.Text = e.Message; }
                };
                void Move(int to)
                {
                    (colors[index], colors[to]) = (colors[to], colors[index]);
                    Display();
                }
                up.Click += (_, _) => Move(index - 1);
                down.Click += (_, _) => Move(index + 1);
                remove.Click += (_, _) => { colors.RemoveAt(index); Display(); };
                rows.Children.Add(row);
            }
        }

        void Sort()
        {
            colors = PhotoPalette.Sort(colors, (PaletteOrder)sort.SelectedIndex).ToList();
            Display();
        }

        async Task Analyze()
        {
            if (photo == null) return;
            pending?.Cancel();
            using var job = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            pending = job;
            var token = job.Token;
            busy.IsVisible = true;
            apply.IsEnabled = rows.IsEnabled = false;
            message.Text = "Выделяем характерные цвета…";
            int number = count.SelectedIndex + 2, currentSeed = seed;
            try
            {
                var result = await Task.Run(() => PhotoPalette.Extract(photo.Samples(), number, currentSeed, token), token);
                token.ThrowIfCancellationRequested();
                colors = result.ToList();
                Sort();
            }
            catch (OperationCanceledException) { }
            catch (InvalidDataException e) { message.Text = e.Message; }
            finally
            {
                if (pending == job)
                {
                    pending = null;
                    busy.IsVisible = false;
                    rows.IsEnabled = true;
                }
            }
        }

        image.PointerPressed += (_, e) =>
        {
            if (photo == null || busy.IsVisible) return;
            var p = e.GetPosition(image);
            double scale = Math.Min(image.Bounds.Width / photo.Width, image.Bounds.Height / photo.Height);
            double x = .5 + (p.X - image.Bounds.Width / 2) / (scale * photo.Width);
            double y = .5 + (p.Y - image.Bounds.Height / 2) / (scale * photo.Height);
            if (x is < 0 or > 1 || y is < 0 or > 1) return;
            if (colors.Count >= 10) { message.Text = "Исключите один цвет перед добавлением нового."; return; }
            var color = photo.At(x, y);
            if (color.Alpha == 0) { message.Text = "Выберите непрозрачный участок."; return; }
            colors.Add(new(color, -1));
            Display();
        };
        close.Click += (_, _) => dialog.Close();
        apply.Click += (_, _) => dialog.Close(preview.Gradient);
        count.SelectionChanged += async (_, _) => await Analyze();
        sort.SelectionChanged += (_, _) => { if (!busy.IsVisible) Sort(); };
        type.SelectionChanged += (_, _) => { if (!busy.IsVisible) Display(); };
        regenerate.Click += async (_, _) => { seed++; await Analyze(); };
        dialog.Closed += (_, _) => lifetime.Cancel();
        var show = dialog.ShowDialog<Gradient?>(owner);
        try
        {
            photo = await Task.Run(() => Photo.Decode(input, lifetime.Token));
            if (!lifetime.IsCancellationRequested)
            {
                bitmap = photo.Preview();
                image.Source = bitmap;
                controls.IsEnabled = true;
                await Analyze();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            message.Text = $"Фотография не прочитана. {e.Message}";
            busy.IsVisible = false;
        }
        try { return await show; }
        finally { bitmap?.Dispose(); }
    }
}
