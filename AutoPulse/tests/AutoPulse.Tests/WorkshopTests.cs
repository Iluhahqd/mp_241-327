using System.Diagnostics.Tracing;
using AutoPulse.Core;
using AutoPulse.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Input;
using AutoPulse.Desktop.Studio;
using Avalonia.VisualTree;
using SkiaSharp;
using Xunit;

namespace AutoPulse.Tests;

public class WorkshopTests
{
    private sealed class NetworkTrace : EventListener
    {
        public bool Requested { get; private set; }
        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "System.Net.Http") EnableEvents(eventSource, EventLevel.Informational);
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventName == "RequestStart") Requested = true;
        }
    }

    [AvaloniaFact]
    public void SwitchingModelsRefreshesTheCabinAndCatalog()
    {
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            var picker = window.FindControl<ComboBox>("ModelPicker")!;
            var scene = window.FindControl<CarView>("Scene")!;
            var name = window.FindControl<TextBlock>("ModelLabel")!.Text;
            Assert.Equal(BodyStyle.Crossover, scene.Body);
            Click(window, "Салон");
            foreach (var body in new[] { BodyStyle.Sedan, BodyStyle.Hatchback, BodyStyle.Crossover })
            {
                picker.SelectedIndex = (int)body;
                Assert.Equal(body, scene.Body);
                Assert.Equal(name, window.FindControl<TextBlock>("ModelLabel")!.Text);
                Assert.True(scene.HasPart("steering"));
                Assert.Equal(body != BodyStyle.Hatchback, scene.HasPart("quarterL"));
                Assert.Equal(body == BodyStyle.Hatchback, scene.HasPart("plateF"));
                Capture(window, body + "-cabin");
            }
            Click(window, "Кузов");
            Click(window, "Ручка передней левой двери");
            Click(window, "Открыть деталь");
            Assert.True(scene.Opened("doorFL"));
            picker.SelectedIndex = (int)BodyStyle.Sedan;
            Assert.False(scene.Opened("doorFL"));
            Click(window, "Передний багажник");
            Assert.True(scene.Opened("hood"));
        }
        finally
        {
            window.Close();
            if (window.OwnedWindows.SingleOrDefault() is { } prompt) Click(prompt, "Не сохранять");
        }
    }

    [AvaloniaFact]
    public void GarageAndQuizDoNotMakeHttpRequests()
    {
        using var trace = new NetworkTrace();
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            Click(window, "Салон");
            Click(window, "Руль");
            Click(window, "Повреждения");
            Click(window, "Обслуживание");
            Click(window.FindControl<Button>("SafetyNav")!);
            Click(window, "Двигатель");
            Click(window, "Давление масла");
            Click(window, "Да");
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.False(trace.Requested);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RepairAndInspectionReportsKeepPricesSeparate()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        using var photo = new SKBitmap(48, 36);
        photo.Erase(SKColors.SteelBlue);
        using var jpg = photo.Encode(SKEncodedImageFormat.Jpeg, 80);
        var data = Convert.ToBase64String(jpg.ToArray());
        var inspection = new Inspection(Guid.NewGuid(), "Автомобиль осмотра", today, BodyStyle.Crossover,
            [new Finding("wingFR", "Повторная покраска, Вмятина", 380, "Рядом с фарой", 3650, data)]);
        var garage = new Garage().Put(inspection);
        foreach (var part in Parts.All.Take(11))
            garage = garage.Put(new Repair(Guid.NewGuid(), part.Key, today, "Вмятина", 2, "Рихтовка",
                "По кромке", data, Standard: new Quote(0, 1900, 200, 50, 100)));
        var file = Path.GetTempFileName();
        try
        {
            await JournalFile.WriteAsync(file, Journal.Empty("Автомобиль журнала").WithGarage(garage));
            var journal = await JournalFile.ReadAsync(file);
            Assert.Equal(22550, journal.Garage.Estimate(1));
            Assert.Equal(3650, journal.Garage.Inspections.Single().Total);
            Assert.Equal(data, journal.Garage.Inspections.Single().Findings.Single().Photo);
            var estimate = ReportPdf.Create(journal, null, false);
            var report = ReportPdf.Create(journal, journal.Garage.Inspections.Single(), false);
            Assert.True(estimate.AsSpan().StartsWith("%PDF-"u8));
            Assert.True(report.AsSpan().StartsWith("%PDF-"u8));
            if (Environment.GetEnvironmentVariable("AUTOPULSE_SCREENSHOTS") is { } dir)
            {
                await File.WriteAllBytesAsync(Path.Combine(dir, "estimate.pdf"), estimate);
                await File.WriteAllBytesAsync(Path.Combine(dir, "inspection.pdf"), report);
            }
        }
        finally { File.Delete(file); }
    }

    [AvaloniaFact]
    public void ClickOnBodyOpensDrawerAndFullScreenCanBeExited()
    {
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var scene = window.FindControl<CarView>("Scene")!;
            var point = scene.TranslatePoint(new Point(scene.Bounds.Width * .56, scene.Bounds.Height * .53), window)!.Value;
            window.MouseMove(point);
            var label = window.FindControl<TextBlock>("HoverLabel")!.Text;
            Assert.Contains(Parts.All, part => part.Name == label);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            window.UpdateLayout();
            Assert.True(window.FindControl<ScrollViewer>("PartDrawer")!.IsVisible);
            Assert.Contains(window.FindControl<StackPanel>("PartContent")!.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == label);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F11 });
            Assert.False(window.FindControl<Border>("Sidebar")!.IsVisible);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.True(window.FindControl<Border>("Sidebar")!.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task InspectionSavesMeasurementsAndDoesNotAddExpenses()
    {
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            var journal = Journal.Empty("Моя машина");
            var newInspection = JournalDialogs.NewInspectionAsync(window, journal);
            var create = Assert.Single(window.OwnedWindows);
            Fields(create)[0].Text = "Другая машина";
            Submit(create);
            var inspecting = await newInspection.WaitAsync(TimeSpan.FromSeconds(2));
            var report = inspecting!.Garage.Inspections.Single();
            var add = JournalDialogs.FindingAsync(window, inspecting, report, "wingFR");
            var form = Assert.Single(window.OwnedWindows);
            var fields = Fields(form);
            fields[0].Text = "301";
            fields[1].Text = "Двойной слой";
            fields[2].Text = "5400";
            form.GetVisualDescendants().OfType<CheckBox>().Single(b => Equals(b.Content, "Повторная покраска")).IsChecked = true;
            Capture(form, "finding");
            Submit(form);
            var saved = await add.WaitAsync(TimeSpan.FromSeconds(2));
            var finding = saved!.Garage.Inspections.Single().Findings.Single();
            Assert.Equal(301, finding.Microns);
            Assert.Equal(5400, finding.Cost);
            Assert.Empty(saved.Entries);
            Assert.Equal("Моя машина", saved.Car);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CatalogAndSafetyQuestionnaireWorkInCompactLayout()
    {
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask) { Width = 930, Height = 600 };
        window.Show();
        try
        {
            Click(window, "Каталог деталей");
            Click(window, "Передняя левая дверь");
            Assert.True(window.FindControl<ScrollViewer>("PartDrawer")!.IsVisible);
            Capture(window, "drawer");
            Click(window, "Открыть деталь");
            Click(window, "Закрыть деталь");
            Click(window, "Отметить повреждение");
            var dialog = Assert.Single(window.OwnedWindows);
            Capture(dialog, "damage");
            dialog.Close();
            Click(window.FindControl<Button>("SafetyNav")!);
            Click(window, "Индикаторы приборной панели");
            Click(window, "ABS");
            Click(window, "Да");
            Click(window, "Не уверен");
            window.UpdateLayout();
            var text = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
            Assert.Contains("Недостаточно данных", text);
            Assert.Contains(Urgency.Stop, text);
            Capture(window, "safety-result");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task DamagePriceAndCompletionUseTheSameWork()
    {
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            var journal = Journal.Empty("Пример");
            var edit = JournalDialogs.DamageAsync(window, journal, "hood");
            Submit(Assert.Single(window.OwnedWindows));
            var damaged = await edit.WaitAsync(TimeSpan.FromSeconds(2));
            var job = Assert.Single(damaged!.Garage.Pending);
            var cost = JournalDialogs.QuoteAsync(window, damaged, job, 1);
            var form = Assert.Single(window.OwnedWindows);
            var fields = Fields(form);
            fields[1].Text = "1500,50";
            fields[4].Text = "250";
            Submit(form);
            var quoted = await cost.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Equal(1250.50m, quoted!.Garage.Estimate(1));
            var finish = JournalDialogs.FinishAsync(window, quoted, quoted.Garage.Pending.Single(), false);
            var completion = Assert.Single(window.OwnedWindows);
            fields = Fields(completion);
            fields[1].Text = "15200";
            fields[2].Text = "1180";
            Submit(completion);
            var done = await finish.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Equal(1180, Assert.Single(done!.Entries).Amount);
            Assert.Empty(done.Garage.Pending);
        }
        finally { window.Close(); }
    }

    private static TextBox[] Fields(Window dialog)
    {
        dialog.UpdateLayout();
        return dialog.GetVisualDescendants().OfType<TextBox>().ToArray();
    }

    private static void Submit(Window dialog)
    {
        dialog.UpdateLayout();
        Click(dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsDefault));
    }

    private static void Click(Window window, string label)
    {
        window.UpdateLayout();
        var button = window.GetVisualDescendants().OfType<Button>()
            .First(b => b.IsEffectivelyVisible && (Equals(b.Content, label) ||
                b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == label)));
        Click(button);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Capture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("AUTOPULSE_SCREENSHOTS") is not { } directory) return;
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(directory, name + ".png"));
    }
}
