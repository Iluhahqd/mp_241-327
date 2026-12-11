using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Spektr.Core;

namespace Spektr.Desktop;

public sealed class GradientSurface : Control
{
    public static readonly StyledProperty<Gradient> GradientProperty =
        AvaloniaProperty.Register<GradientSurface, Gradient>(nameof(Gradient), GradientPresets.Default);

    public static readonly StyledProperty<double> RadiusProperty =
        AvaloniaProperty.Register<GradientSurface, double>(nameof(Radius), 12);

    public static readonly StyledProperty<bool> HorizontalRampProperty =
        AvaloniaProperty.Register<GradientSurface, bool>(nameof(HorizontalRamp));

    static GradientSurface() => AffectsRender<GradientSurface>(GradientProperty, RadiusProperty, HorizontalRampProperty);

    public Gradient Gradient
    {
        get => GetValue(GradientProperty);
        set => SetValue(GradientProperty, value);
    }

    public double Radius
    {
        get => GetValue(RadiusProperty);
        set => SetValue(RadiusProperty, value);
    }

    public bool HorizontalRamp
    {
        get => GetValue(HorizontalRampProperty);
        set => SetValue(HorizontalRampProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        var line = HorizontalRamp
            ? new GradientLine(0, 0, Bounds.Width, 0)
            : Gradient.GetLine(Bounds.Width, Bounds.Height);

        var stops = new GradientStops();
        foreach (var stop in Gradient.Stops)
            stops.Add(new GradientStop(Color.FromRgb(stop.Color.Red, stop.Color.Green, stop.Color.Blue), stop.Position / 100d));

        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(line.StartX, line.StartY, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(line.EndX, line.EndY, RelativeUnit.Absolute),
            GradientStops = stops
        };

        context.DrawRectangle(brush, null, new Rect(Bounds.Size), Radius, Radius);
    }
}

public sealed class PreviewBackdrop : Control
{
    private static readonly Brush Dot = new SolidColorBrush(Color.Parse("#36BDA9FF"));

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var brush = new RadialGradientBrush
        {
            Center = new RelativePoint(.5, .57, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(.57, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(.62, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Color.Parse("#352453"), 0),
                new GradientStop(Color.Parse("#18142B"), 1)
            ]
        };
        context.DrawRectangle(brush, null, new Rect(Bounds.Size));
        for (double x = 18; x < Bounds.Width; x += 21)
        for (double y = 18; y < Bounds.Height; y += 21)
            context.DrawEllipse(Dot, null, new Point(x, y), .72, .72);
    }
}
