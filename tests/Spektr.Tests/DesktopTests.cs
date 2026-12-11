using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Spektr.Core;
using Spektr.Desktop;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Spektr.Tests.DesktopTestApp))]

namespace Spektr.Tests;

public static class DesktopTestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class DesktopTests
{
    [AvaloniaFact]
    public void EditingControlsUpdateThePreview()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var phone = window.FindControl<GradientSurface>("PhoneGradient")!;
            var rows = window.FindControl<StackPanel>("StopRows")!;
            var angle = window.FindControl<TextBox>("AngleInput")!;

            angle.Text = "225";
            Commit(angle);
            Assert.Equal(225, phone.Gradient.Angle);

            var firstRow = Assert.IsType<Grid>(rows.Children[0]);
            var hex = Assert.IsType<TextBox>(firstRow.Children[1]);
            hex.Text = "#FF0099";
            Commit(hex);
            Assert.Equal(RgbColor.Parse("#FF0099"), phone.Gradient.Stops[0].Color);

            Click(window, "AddStopButton");
            Assert.Equal(4, phone.Gradient.Stops.Count);
            Assert.Equal(4, rows.Children.Count);
            var addedRow = Assert.IsType<Grid>(rows.Children[2]);
            var addRowRemove = Assert.IsType<Button>(addedRow.Children[4]);
            addRowRemove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(3, phone.Gradient.Stops.Count);
            Assert.Contains("изменён", window.FindControl<TextBlock>("FileLabel")!.Text);

            if (Environment.GetEnvironmentVariable("SPEKTR_TEST_SCREENSHOT") is { } screenshot)
            {
                Click(window, "ResetButton");
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(screenshot);
            }
        }
        finally
        {
            Click(window, "ResetButton");
            window.Close();
        }
    }

    [AvaloniaFact]
    public void F1OpensHelpWithCliExamples()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F1 });
            var help = Assert.Single(window.OwnedWindows);
            Assert.Equal("Справка Спектра", help.Title);
            help.Close();
        }
        finally
        {
            window.Close();
        }
    }

    private static void Commit(TextBox textBox) =>
        textBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

    private static void Click(Window window, string name) =>
        window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
