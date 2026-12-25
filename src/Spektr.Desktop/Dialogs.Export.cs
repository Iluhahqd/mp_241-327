using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Spektr.Core;

namespace Spektr.Desktop;

internal static partial class Dialogs
{
    public static Task ShowExportAsync(Window owner, Gradient gradient, double time)
    {
        var body = new StackPanel { Spacing = 12 };
        var dialog = Panel(owner, "Экспорт градиента", 588, 760, body);
        var preview = new GradientSurface { Gradient = gradient };
        var sample = new Border { Height = 146, Padding = new Thickness(6), Child = preview,
            Classes = { "panel" } };
        preview.Seek(time, false);
        var status = Paragraph("");
        var controls = new StackPanel { Spacing = 9 };
        var format = Choices(["PNG", "JPEG", "WebP", "GIF", "MP4"]);
        var sizes = new[] { (1920, 1080), (2560, 1440), (3840, 2160), (1080, 1920), (1080, 1080) };
        var preset = Choices([..sizes.Select(pair => $"{pair.Item1} × {pair.Item2}"), "Свой размер"]);
        var width = Field("1920", 72);
        var height = Field("1080", 72);
        width.Name = "ExportWidth";
        height.Name = "ExportHeight";
        ToolTip.SetTip(width, "Ширина в пикселях");
        ToolTip.SetTip(height, "Высота в пикселях");
        var ratio = new CheckBox { Content = "Пропорции", FontSize = 13 };
        var quality = Field("92", 61);
        var fps = Field(gradient.Motion.Fps.ToString(), 58);
        var duration = Field(gradient.Motion.CycleSeconds.ToString("0.######", CultureInfo.InvariantCulture), 90);
        var alpha = new CheckBox { Content = "Сохранить прозрачность", IsChecked = true };
        var save = Action("Сохранить…", true);
        var copy = Action("Копировать кадр");
        var cancel = Action("Закрыть");
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 5, IsVisible = false };
        var codeFormat = Choices(GradientExport.All.Select(e => e.Name).ToArray());
        var code = CodeBox("", 85);
        var copyCode = Action("Копировать код");
        var saveCode = Action("Сохранить код…");
        var source = new StackPanel { Spacing = 8 };
        var encoder = Action("Указать FFmpeg…");
        var caption = Paragraph("");
        caption.Classes.Add("muted");
        var sizeRow = Flow(width, Caption("×"), height, ratio);
        var video = Flow(Caption("Кадров / с"), fps, Caption("Секунд"), duration);
        var compression = Flow(Caption("Качество, %"), quality);
        var actions = Flow(save, copy, cancel);
        CancellationTokenSource? job = null;
        double aspect = 16d / 9;
        bool sync = false;

        static TextBlock Caption(string text) => new() { Text = text, Classes = { "label" } };
        static WrapPanel Flow(params Control[] items)
        {
            var row = new WrapPanel();
            foreach (var item in items)
            {
                item.Margin = new Thickness(0, 0, 7, 2);
                row.Children.Add(item);
            }
            return row;
        }

        void FitPreview()
        {
            if (!int.TryParse(width.Text, out int w) || !int.TryParse(height.Text, out int h) || w <= 0 || h <= 0) return;
            double scale = Math.Min(Math.Max(1, sample.Bounds.Width - 16) / w, 130d / h);
            preview.Width = Math.Max(1, w * scale);
            preview.Height = Math.Max(1, h * scale);
            preview.Radius = Math.Min(7, Math.Min(preview.Width, preview.Height) / 4);
        }
        sample.SizeChanged += (_, _) => FitPreview();
        MediaFormat Format() => (MediaFormat)format.SelectedIndex;
        void Refresh()
        {
            var kind = Format();
            video.IsVisible = kind is MediaFormat.Gif or MediaFormat.Mp4;
            compression.IsVisible = kind != MediaFormat.Png;
            alpha.IsVisible = kind is MediaFormat.Png or MediaFormat.Webp or MediaFormat.Gif;
            encoder.IsVisible = kind == MediaFormat.Mp4;
            preview.Opaque = !alpha.IsVisible || alpha.IsChecked != true;
            preview.Seek(video.IsVisible ? 0 : time, false);
            save.IsEnabled = kind != MediaFormat.Mp4 || GradientImage.FindEncoder() != null;
            caption.Text = kind switch
            {
                MediaFormat.Gif => "GIF поддерживает до 256 цветов и только полную прозрачность.",
                MediaFormat.Mp4 when !save.IsEnabled => "Укажите программу FFmpeg с поддержкой libx264.",
                MediaFormat.Mp4 => "Видео без звука. Обе стороны должны быть чётными.",
                MediaFormat.Jpeg => "Прозрачные области будут на белом фоне.",
                _ => $"Кадр на отметке {time:0.##} с"
            };
        }
        encoder.Click += async (_, _) =>
        {
            var files = await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Выберите локальный FFmpeg" });
            if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
            {
                Environment.SetEnvironmentVariable("SPEKTR_FFMPEG", path);
                Refresh();
            }
        };
        alpha.IsCheckedChanged += (_, _) => Refresh();
        format.SelectionChanged += (_, _) => Refresh();
        Refresh();
        preset.SelectionChanged += (_, _) =>
        {
            if (preset.SelectedIndex < 0 || preset.SelectedIndex >= sizes.Length) return;
            sync = true;
            var (w, h) = sizes[preset.SelectedIndex];
            width.Text = w.ToString();
            height.Text = h.ToString();
            aspect = (double)w / h;
            sync = false;
            FitPreview();
        };
        ratio.IsCheckedChanged += (_, _) =>
        {
            if (int.TryParse(width.Text, out int w) && int.TryParse(height.Text, out int h) && w > 0 && h > 0)
                aspect = (double)w / h;
        };
        void UpdateSize(TextBox from, TextBox other, double multiplier)
        {
            if (sync || !int.TryParse(from.Text, out int n) || n is < 1 or > 8192) return;
            sync = true;
            preset.SelectedIndex = sizes.Length;
            if (ratio.IsChecked == true) other.Text = Math.Max(1, Math.Round(n * multiplier)).ToString();
            sync = false;
            FitPreview();
        }
        width.TextChanging += (_, _) => UpdateSize(width, height, 1 / aspect);
        height.TextChanging += (_, _) => UpdateSize(height, width, aspect);
        ExportOptions Options(bool clipboard)
        {
            static int Number(TextBox field) => int.TryParse(field.Text, out int n) ? n : 0;
            double.TryParse(duration.Text?.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double length);
            var o = new ExportOptions(clipboard ? MediaFormat.Png : Format(), Number(width), Number(height),
                !clipboard && compression.IsVisible ? Number(quality) : 100,
                !clipboard && video.IsVisible ? Number(fps) : 24, !clipboard && video.IsVisible ? length : 1,
                alpha.IsVisible && alpha.IsChecked == true, time);
            o.Validate();
            return o;
        }
        async Task<string?> Choose(string ext, string name)
        {
            var file = await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить результат", SuggestedFileName = $"gradient.{ext}", DefaultExtension = ext,
                FileTypeChoices = [new(name) { Patterns = [$"*.{ext}"] }], ShowOverwritePrompt = true
            });
            return file == null ? null : file.TryGetLocalPath() ?? throw new IOException("Выберите локальную папку.");
        }
        async Task Render(bool clipboard)
        {
            if (job != null) return;
            try
            {
                var options = Options(clipboard);
                var ext = Format() == MediaFormat.Jpeg ? "jpg" : Format().ToString().ToLowerInvariant();
                var path = clipboard ? null : await Choose(ext, Format().ToString().ToUpperInvariant());
                if (!clipboard && path == null) return;
                using var current = new CancellationTokenSource();
                job = current;
                var token = current.Token;
                controls.IsEnabled = source.IsEnabled = save.IsEnabled = copy.IsEnabled = false;
                bar.Value = 0;
                bar.IsVisible = true;
                cancel.Content = "Отменить";
                status.Text = "Подготовка…";
                var progress = new Progress<double>(p =>
                {
                    if (job != current) return;
                    bar.Value = p;
                    status.Text = $"Экспорт   {p:P0}";
                });
                if (clipboard)
                {
                    using var buffer = new MemoryStream();
                    await Task.Run(() => GradientImage.Write(gradient, options, buffer, progress, token), token);
                    token.ThrowIfCancellationRequested();
                    buffer.Position = 0;
                    using var bitmap = new Bitmap(buffer);
                    if (dialog.Clipboard == null) throw new NotSupportedException("Буфер изображений недоступен.");
                    await dialog.Clipboard.SetBitmapAsync(bitmap);
                    status.Text = "Кадр скопирован";
                }
                else
                {
                    await GradientImage.SaveAsync(path!, gradient, options, progress, token);
                    status.Text = $"Сохранено в «{Path.GetFileName(path)}»";
                }
            }
            catch (OperationCanceledException) { status.Text = "Экспорт отменён"; }
            catch (Exception e) { status.Text = $"Не удалось экспортировать. {e.Message}"; }
            finally
            {
                job = null;
                bar.IsVisible = false;
                controls.IsEnabled = source.IsEnabled = copy.IsEnabled = true;
                cancel.Content = "Закрыть";
                Refresh();
            }
        }
        save.Click += async (_, _) => await Render(false);
        copy.Click += async (_, _) => await Render(true);
        dialog.Closing += (_, e) => { if (job != null) { e.Cancel = true; job.Cancel(); } };
        cancel.Click += (_, _) => { if (job != null) job.Cancel(); else dialog.Close(); };

        IGradientExporter Exporter() => GradientExport.All[codeFormat.SelectedIndex];
        void UpdateCode()
        {
            var exporter = Exporter();
            bool ok = GradientExport.Supports(gradient, exporter.Id);
            copyCode.IsEnabled = saveCode.IsEnabled = ok;
            code.TextWrapping = ok ? Avalonia.Media.TextWrapping.NoWrap : Avalonia.Media.TextWrapping.Wrap;
            code.Text = ok ? exporter.Export(gradient) : "Для точной передачи этой формы сохраните изображение в разделе выше.";
        }
        codeFormat.SelectionChanged += (_, _) => UpdateCode();
        UpdateCode();
        copyCode.Click += async (_, _) =>
        {
            try { await dialog.Clipboard!.SetTextAsync(Exporter().Export(gradient)); status.Text = "Код скопирован"; }
            catch (Exception e) { status.Text = e.Message; }
        };
        saveCode.Click += async (_, _) =>
        {
            try
            {
                var exporter = Exporter();
                if (await Choose(exporter.Extension, exporter.Name) is not { } path) return;
                await AtomicFile.WriteTextAsync(path, exporter.Export(gradient) + "\n");
                status.Text = $"Код сохранён в «{Path.GetFileName(path)}»";
            }
            catch (Exception e) { status.Text = e.Message; }
        };
        foreach (var control in new Control[] { Flow(format, preset), sizeRow, video, compression, alpha, encoder, caption })
            controls.Children.Add(control);
        foreach (var control in new Control[] { Heading("Код исходной формы"), codeFormat, code, Flow(copyCode, saveCode) })
            source.Children.Add(control);
        foreach (var control in new Control[] { sample, controls, actions, bar, status, source })
            body.Children.Add(control);
        return dialog.ShowDialog(owner);
    }
}
