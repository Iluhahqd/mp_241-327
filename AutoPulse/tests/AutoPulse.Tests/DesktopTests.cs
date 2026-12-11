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

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
