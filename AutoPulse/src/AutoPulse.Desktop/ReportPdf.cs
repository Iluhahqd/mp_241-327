using AutoPulse.Core;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using SkiaSharp;
using static AutoPulse.Desktop.JournalDialogs;

namespace AutoPulse.Desktop;

public partial class MainWindow
{
    private async void Export(Inspection? inspection)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Экспорт в PDF", SuggestedFileName = inspection is null ? "Смета.pdf" : "Осмотр.pdf",
                DefaultExtension = "pdf", ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }]
            });
            if (file is null) return;
            if (file.TryGetLocalPath() is not { } path || !path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Выберите локальный файл с расширением .pdf.");
            var bytes = ReportPdf.Create(_session.Current, inspection, _isDemo && inspection == null);
            await File.WriteAllBytesAsync(path, bytes);
            Status.Text = $"Готово · {Path.GetFileName(path)}";
        }
        catch (Exception error) when (IsFileProblem(error) || error is InvalidOperationException)
        {
            await ShowMessageAsync(this, "Не удалось записать PDF", error.Message);
        }
    }
}

internal static class ReportPdf
{
    public static byte[] Create(Journal journal, Inspection? inspection, bool demo)
    {
        using var output = new MemoryStream();
        using var document = SKDocument.CreatePdf(output) ?? throw new InvalidOperationException("PDF недоступен.");
        using var regular = Font("Regular");
        using var bold = Font("Bold");
        using var ink = new SKPaint { IsAntialias = true };
        var navy = new SKColor(16, 34, 58);
        var teal = new SKColor(0, 108, 145);
        var muted = new SKColor(67, 87, 109);
        int page = 0;
        float y = 0;
        SKCanvas canvas = null!;

        void Begin()
        {
            if (page > 0) document.EndPage();
            page++;
            canvas = document.BeginPage(595, 842);
            ink.Color = navy;
            canvas.DrawRect(0, 0, 595, 68, ink);
            ink.Typeface = bold;
            ink.TextSize = 18;
            ink.Color = SKColors.White;
            canvas.DrawText("АвтоПульс", 36, 41, ink);
            ink.TextSize = 12;
            ink.Color = new SKColor(107, 221, 255);
            canvas.DrawText(inspection == null ? "СМЕТА РЕМОНТА" : "ОСМОТР ПЕРЕД ПОКУПКОЙ", 362, 39, ink);
            ink.TextSize = 10;
            ink.Color = muted;
            canvas.DrawText("По данным пользователя   /   Предварительная оценка", 36, 815, ink);
            canvas.DrawText($"{page:00}", 536, 815, ink);
            y = 102;
        }

        void Line(string value, int size = 11, bool strong = false, SKColor? color = null)
        {
            var remaining = value.Trim();
            while (remaining.Length > 0)
            {
                if (y > 784) Begin();
                ink.Typeface = strong ? bold : regular;
                ink.TextSize = size;
                ink.Color = color ?? navy;
                int length = Math.Min(remaining.Length, 125);
                while (length > 1 && ink.MeasureText(remaining[..length]) > 518) length--;
                if (length < remaining.Length && remaining.LastIndexOf(' ', length) is > 0 and var space) length = space;
                canvas.DrawText(remaining[..length], 36, y, ink);
                remaining = remaining[length..].TrimStart();
                y += size + 7;
            }
        }

        void Section(string name)
        {
            if (y > 692) Begin();
            ink.Color = new SKColor(211, 223, 235);
            canvas.DrawRect(36, y, 522, 1, ink);
            y += 23;
            Line(name, 13, true);
        }

        Begin();
        if (inspection != null)
        {
            Line(inspection.Car, 20, true);
            Line($"{Bodies[(int)inspection.Body]}   /   {Labels.Date(inspection.Date)}   /   Проверено деталей · {inspection.Findings.Count}", 11, false, muted);
            Line($"Оценка · {Labels.Money(inspection.Total)}   /   Указано цен · {inspection.Findings.Count(f => f.Cost != null)}", 14, true, teal);
            foreach (var f in inspection.Findings.OrderBy(f => f.State == States[0]))
            {
                Section(Parts.Get(f.Part).Name + "   /   " + f.State);
                var thickness = f.Microns is { } um ? um + " мкм" : "Без замера";
                var cost = f.Cost is { } amount ? Labels.Money(amount) : "Цена не указана";
                Line(thickness + "   /   " + cost, 11, true, teal);
                Line(f.Comment);
                if (f.Photo is null) continue;
                using var codec = SKCodec.Create(new MemoryStream(Convert.FromBase64String(f.Photo)));
                if (codec is null || (long)codec.Info.Width * codec.Info.Height > 2_000_000)
                    throw new InvalidDataException("Повреждён снимок осмотра.");
                using var photo = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Не удалось прочитать фото.");
                if (y > 650) Begin();
                float factor = Math.Min(240f / photo.Width, 116f / photo.Height);
                canvas.DrawBitmap(photo, SKRect.Create(36, y, factor * photo.Width, factor * photo.Height));
                y += factor * photo.Height + 10;
            }
        }
        else
        {
            var garage = journal.Garage;
            Line(journal.Car + "   " + garage.Year, 20, true);
            Line(Labels.Date(DateOnly.FromDateTime(DateTime.Today)) + (demo ? "   /   Демонстрационный журнал" : ""), 11, false, muted);
            var jobs = garage.Pending.ToArray();
            for (int i = 0; i < 3; i++)
            {
                int count = jobs.Count(job => job.Price(i) != null);
                var sum = count == 0 ? "нет цен" : Labels.Money(garage.Estimate(i));
                Line($"{Variants[i]}    /    {sum}    /    оценено работ · {count} из {jobs.Length}", 13, true, teal);
            }
            foreach (var job in jobs)
            {
                Section($"{Parts.Get(job.Part).Name}   /   {job.Method}");
                Line($"{job.Issue}   /   {Severity[job.Severity]}   /   {Labels.Date(job.Date)}", 11, false, muted);
                Line(job.Comment);
                for (int i = 0; i < 3; i++)
                {
                    if (job.Price(i) is not { } q) continue;
                    Line($"{Variants[i]}    /    {Labels.Money(q.Total)}", 11, true, teal);
                    Line($"Детали {Labels.Money(q.Parts)}   ·   Работа {Labels.Money(q.Labour)}   ·   Материалы {Labels.Money(q.Materials)}   ·   Прочее {Labels.Money(q.Extra)}   ·   Скидка {Labels.Money(q.Discount)}", 10);
                }
            }
        }
        document.EndPage();
        document.Close();
        return output.ToArray();
    }

    private static SKTypeface Font(string weight)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://AutoPulse.Desktop/Assets/Manrope-{weight}.ttf"));
        using var bytes = SKData.Create(stream);
        return SKTypeface.FromData(bytes);
    }
}
