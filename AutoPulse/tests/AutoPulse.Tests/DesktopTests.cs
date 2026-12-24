using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using AutoPulse.Core;
using AutoPulse.Desktop;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(AutoPulse.Tests.DesktopTestApp))]

namespace AutoPulse.Tests;

public static class DesktopTestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class DesktopTests
{
    [AvaloniaFact]
    public void ScenarioChangesTheDashboardAndPersistsThePreference()
    {
        Preferences? saved = null;
        var window = new MainWindow(new Preferences(), settings =>
        {
            saved = settings;
            return Task.CompletedTask;
        });
        window.Show();
        try
        {
            Click(window.FindControl<Button>("ForecastNav")!);
            Assert.Equal(Labels.Money(14_000), window.FindControl<TextBlock>("ReserveLabel")!.Text);
            var scenarios = window.FindControl<StackPanel>("ScenarioRows")!;
            var calm = Assert.IsType<Button>(scenarios.Children[0]);
            Assert.Equal("Езжу реже", AutomationProperties.GetName(calm));
            Click(calm);

            Assert.Equal(DrivingPace.Calm, saved?.Pace);
            Assert.Equal(Labels.Money(10_500), window.FindControl<TextBlock>("ReserveLabel")!.Text);
            Assert.Contains("−", window.FindControl<TextBlock>("ReserveDifference")!.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void FiltersJournalAndOpensHelp()
    {
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            Click(window.FindControl<Button>("JournalNav")!);
            var category = window.FindControl<ComboBox>("CategoryBox")!;
            category.SelectedIndex = 1;

            var rows = window.FindControl<StackPanel>("JournalRows")!;
            Assert.Equal(4, rows.Children.Count);

            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F1 });
            var help = Assert.Single(window.OwnedWindows);
            Assert.Equal("Справка Автопульса", help.Title);
            help.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ExpensesDrillDownKeepsTheSelectedPeriod()
    {
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            Capture(window, "garage");
            Click(window.FindControl<Button>("ForecastNav")!);
            Capture(window, "forecast");
            Click(window.FindControl<Button>("ExpensesNav")!);
            Capture(window, "expenses");
            window.FindControl<ComboBox>("ReportPeriod")!.SelectedIndex = 1;
            Assert.Equal(Labels.Money(6_920), window.FindControl<TextBlock>("TotalSpent")!.Text);
            var rows = window.FindControl<StackPanel>("ExpenseRows")!;
            Click(Assert.IsType<Button>(rows.Children[0]));
            Assert.True(window.FindControl<StackPanel>("JournalPage")!.IsVisible);
            Assert.Equal(1, window.FindControl<ComboBox>("JournalPeriod")!.SelectedIndex);
            Assert.Equal(2, window.FindControl<StackPanel>("JournalRows")!.Children.Count);
            Capture(window, "journal");
            Click(window.FindControl<Button>("PlansNav")!);
            Capture(window, "plans");
            foreach (var name in new[] { "Workshop", "Inspect", "Safety" })
            {
                Click(window.FindControl<Button>(name + "Nav")!);
                Capture(window, name);
            }
            Click(window.FindControl<Button>("HomeNav")!);
            window.Width = 930;
            window.Height = 600;
            Capture(window, "compact");
            window.FindControl<ComboBox>("ThemeBox")!.SelectedIndex = 1;
            window.Width = 1440;
            window.Height = 960;
            Capture(window, "light");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task EmptyJournalCanReceiveItsFirstExpense()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var window = new MainWindow(new Preferences(), _ => Task.CompletedTask);
        window.Show();
        try
        {
            var empty = Journal.Empty("Лада");
            var task = JournalDialogs.EditEntryAsync(window, empty, today);
            var dialog = Assert.Single(window.OwnedWindows);
            var form = Assert.IsType<StackPanel>(dialog.Content);
            var fields = form.Children.OfType<Grid>().SelectMany(row => row.Children).OfType<TextBox>().ToArray();
            fields[0].Text = "Мойка";
            fields[1].Text = today.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
            fields[2].Text = "12000";
            fields[3].Text = "400,50";
            Click(form.Children.OfType<StackPanel>().Single().Children.OfType<Button>().Single(button => button.IsDefault));
            var saved = await task.WaitAsync(TimeSpan.FromSeconds(2));
            var entry = Assert.Single(saved!.Entries);
            Assert.Equal(400.50m, entry.Amount);
            Assert.Equal(today, entry.Date);
        }
        finally
        {
            window.Close();
        }
    }

    private static void Capture(Window window, string page)
    {
        if (Environment.GetEnvironmentVariable("AUTOPULSE_SCREENSHOTS") is not { } directory)
            return;

        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(directory, page + ".png"));
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
