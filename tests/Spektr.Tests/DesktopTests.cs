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
            if (Environment.GetEnvironmentVariable("SPEKTR_TEST_SCREENSHOT") is { } screenshot)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(screenshot);
            }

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
        }
        finally
        {
            Click(window, "ResetButton");
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PickerFollowsReverseUndoAndRedo()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.FindControl<Slider>("Probe")!.Value = 0;
            var hex = window.FindControl<Button>("CopySample")!;
            Assert.Contains("#4239D2", hex.Content!.ToString());
            Click(window, "ReverseButton");
            Assert.Contains("#FFA171", hex.Content!.ToString());
            Click(window, "UndoButton");
            Assert.Contains("#4239D2", hex.Content!.ToString());
            Click(window, "RedoButton");
            Assert.Contains("#FFA171", hex.Content!.ToString());
            Click(window, "UndoButton");
        }
        finally
        {
            Click(window, "ResetButton");
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PhonePngContainsTheGradientWithoutDecorations()
    {
        using var stream = new MemoryStream();
        GradientImage.SavePng(GradientPresets.Default.WithAngle(90), stream);
        stream.Position = 0;
        using var bitmap = SkiaSharp.SKBitmap.Decode(stream);
        Assert.Equal(1080, bitmap.Width);
        Assert.Equal(1920, bitmap.Height);
        foreach (var position in new[] { 0, 25, 75, 100 })
        {
            var expected = GradientPresets.Default.ColorAt(position);
            var actual = bitmap.GetPixel(1079 * position / 100, 0);
            Assert.Equal(255, actual.Alpha);
            Assert.InRange(Math.Abs(actual.Red - expected.Red), 0, 2);
            Assert.InRange(Math.Abs(actual.Green - expected.Green), 0, 2);
            Assert.InRange(Math.Abs(actual.Blue - expected.Blue), 0, 2);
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
