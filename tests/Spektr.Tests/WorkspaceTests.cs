using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Spektr.Core;
using Spektr.Desktop;
using Xunit;

namespace Spektr.Tests;

public sealed class WorkspaceTests
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Press(Window window, string name) => Click(window.FindControl<Button>(name)!);
    private static Button Labeled(Window dialog, string label) =>
        dialog.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == label);
    private static void Frame(Window window, string name)
    {
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        if (Environment.GetEnvironmentVariable("SPEKTR_TEST_SCREENSHOT") is not { } path) return;
        using var image = window.CaptureRenderedFrame();
        Assert.NotNull(image);
        image.Save(Path.Combine(Path.GetDirectoryName(path)!, $"{name}.png"));
    }

    [AvaloniaFact]
    public void ShapeToolbarPlaybackAndThemesShareOneDocument()
    {
        var w = new MainWindow { Width = 1100, Height = 740 };
        w.Show();
        try
        {
            var canvas = w.FindControl<GradientSurface>("CanvasGradient")!;
            var shapes = w.FindControl<UniformGrid>("KindGrid")!;
            foreach (var kind in Enum.GetValues<GradientKind>())
            {
                Click((Button)shapes.Children[(int)kind]);
                Assert.Equal(kind, canvas.Gradient.Shape.Kind);
                Assert.Equal(GradientPresets.Default.Stops, canvas.Gradient.Stops);
            }
            var origin = canvas.Gradient;
            Press(w, "DuplicateButton");
            Assert.Equal(4, canvas.Gradient.Stops.Count);
            Press(w, "DistributeButton");
            Assert.Equal(33, canvas.Gradient.Stops[1].Position);
            var rows = w.FindControl<StackPanel>("StopRows")!;
            Click((Button)((Grid)rows.Children[0]).Children[5]);
            Press(w, "RandomButton");
            Assert.True(canvas.Gradient.Stops[0].Locked);
            Assert.Equal(origin.Stops[0].Color, canvas.Gradient.Stops[0].Color);
            Press(w, "ZoomIn");
            Assert.Equal("125%", w.FindControl<Button>("ZoomReset")!.Content);
            Press(w, "ZoomOut");
            Press(w, "ZoomReset");
            Press(w, "GuidesButton");
            Assert.False(canvas.Guides);
            Press(w, "GuidesButton");
            w.FindControl<ComboBox>("ThemeBox")!.SelectedIndex = 1;
            Assert.Equal(ThemeVariant.Light, w.ActualThemeVariant);
            Press(w, "MotionButton");
            var effects = w.FindControl<ComboBox>("AnimationType")!;
            foreach (var motion in Enum.GetValues<MotionKind>())
            {
                effects.SelectedIndex = (int)motion;
                Assert.Equal(motion, canvas.Gradient.Motion.Kind);
            }
            Press(w, "PlayButton");
            Assert.True(canvas.Playing);
            Press(w, "PlayButton");
            Assert.False(canvas.Playing);
            w.FindControl<Slider>("Timeline")!.Value = 1.25;
            Assert.Equal(1.25, canvas.Time);
            Frame(w, "motion");
            Press(w, "HomeButton");
            Assert.Equal(0, canvas.Time);
            Press(w, "PlayButton");
            Press(w, "StopButton");
            Assert.False(canvas.Playing);
            Press(w, "FullButton");
            Assert.False(w.FindControl<Border>("Header")!.IsVisible);
            Press(w, "ExitFull");
            Press(w, "GeometryButton");
            Press(w, "PhoneMode");
            Assert.True(w.FindControl<Viewbox>("PhonePreview")!.IsVisible);
            Frame(w, "phone");
            Press(w, "CanvasMode");
            w.FindControl<ComboBox>("ThemeBox")!.SelectedIndex = 2;
            Assert.Equal(ThemeVariant.Dark, w.ActualThemeVariant);
            Press(w, "HistoryButton");
            var history = Assert.Single(w.OwnedWindows);
            Frame(history, "history");
            history.Close();
        }
        finally { Press(w, "ResetButton"); w.Close(); }
    }

    [AvaloniaFact]
    public void DrawerAndAdditionalCommandsFitNarrowWindows()
    {
        var w = new MainWindow { Width = 360, Height = 690 };
        w.Show();
        try
        {
            Assert.True(w.FindControl<UniformGrid>("Nav")!.IsVisible);
            Frame(w, "small");
            Press(w, "Browse");
            Assert.True(w.FindControl<Border>("Library")!.IsVisible);
            Frame(w, "drawer");
            Press(w, "Inspect");
            Assert.False(w.FindControl<Border>("Library")!.IsVisible);
            Assert.True(w.FindControl<Border>("Inspector")!.IsVisible);
            Frame(w, "inspector");
            Press(w, "More");
            var menu = Assert.Single(w.OwnedWindows);
            Frame(menu, "menu");
            menu.Close();
        }
        finally { w.Close(); }
    }

    [AvaloniaFact]
    public async Task PalettePhotoAndExportDialogsAreInteractive()
    {
        var w = new MainWindow();
        w.Show();
        try
        {
            Press(w, "EditSelected");
            var editor = Assert.Single(w.OwnedWindows);
            Frame(editor, "colors");
            var plane = editor.GetVisualDescendants().OfType<ColorPlane>().Single();
            var point = plane.TranslatePoint(new Point(45, 45), editor)!.Value;
            editor.MouseDown(point, MouseButton.Left);
            editor.MouseUp(point, MouseButton.Left);
            var boxes = editor.GetVisualDescendants().OfType<ComboBox>().ToArray();
            boxes[^1].SelectedIndex = (int)Harmony.Tetrad;
            Click(Labeled(editor, "Вся палитра"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var canvas = w.FindControl<GradientSurface>("CanvasGradient")!;
            Assert.Equal(4, canvas.Gradient.Stops.Count);
            Assert.NotEqual(GradientPresets.Default.Stops[0].Color, canvas.Gradient.Stops[0].Color);
            Press(w, "ExportButton");
            var export = Assert.Single(w.OwnedWindows);
            Frame(export, "export");
            export.GetVisualDescendants().OfType<ComboBox>().First().SelectedIndex = 3;
            Frame(export, "gif");
            Click(Labeled(export, "Закрыть"));
            using var stream = StudioTests.TestPhoto(800, 500);
            var task = Dialogs.PhotoAsync(w, canvas.Gradient, stream);
            var photo = Assert.Single(w.OwnedWindows);
            for (int i = 0; i < 100 && !Labeled(photo, "Применить").IsEnabled; i++) await Task.Delay(10);
            Frame(photo, "photo");
            Assert.True(Labeled(photo, "Применить").IsEnabled);
            Click(Labeled(photo, "↓"));
            Click(Labeled(photo, "Применить"));
            var result = await task;
            Assert.NotNull(result);
            Assert.Equal("#0000FF", result.Stops[0].Color.Hex);
            Assert.Equal(2, result.Stops.Count);
        }
        finally { Press(w, "ResetButton"); w.Close(); }
    }

    [AvaloniaFact]
    public void PointerMovesCenterStopAndMeshNode()
    {
        var w = new MainWindow();
        w.Show();
        try
        {
            var canvas = w.FindControl<GradientSurface>("CanvasGradient")!;
            var ramp = w.FindControl<GradientSurface>("RampGradient")!;
            void Drag(GradientSurface target, int index, int dx, int dy)
            {
                var start = target.TranslatePoint(target.Handles()[index], w)!.Value;
                var end = start + new Point(dx, dy);
                w.MouseDown(start, MouseButton.Left);
                w.MouseMove(end);
                w.MouseUp(end, MouseButton.Left);
            }
            w.UpdateLayout();
            Drag(canvas, -1, 60, 20);
            Assert.True(canvas.Gradient.Shape.CenterX > .5);
            Drag(ramp, 1, -60, 0);
            Assert.True(canvas.Gradient.Stops[1].Position < 52);
            Click((Button)w.FindControl<UniformGrid>("KindGrid")!.Children[(int)GradientKind.Mesh]);
            Drag(canvas, 0, 32, 15);
            Assert.NotNull(canvas.Gradient.Stops[0].Y);
            Press(w, "UndoButton");
            Assert.Null(canvas.Gradient.Stops[0].Y);
        }
        finally { Press(w, "ResetButton"); w.Close(); }
    }
}
