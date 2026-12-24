using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Spektr.Core;

namespace Spektr.Desktop;

// Прямоугольник насыщенности и яркости HSV, под ним — шкала тона.
// Храним H отдельно, чтобы выбор белого или чёрного не сбрасывал тон.
internal sealed class ColorPlane : Control
{
    private readonly LinearGradientBrush _rainbow = Horizontal();
    private static readonly Pen Outline = new(Brush.Parse("#77000000"), 4);
    private static readonly Pen Ring = new(Brushes.White, 2);
    private double _h, _s, _v;
    private bool? _hueDrag;
    public event Action<RgbColor>? Picked;
    private Rect Area => new(6, 6, Math.Max(1, Bounds.Width - 12), Math.Max(1, Bounds.Height - 48));
    private Rect Strip => new(6, Bounds.Height - 25, Area.Width, 15);

    public ColorPlane()
    {
        Height = 212;
        Cursor = new Cursor(StandardCursorType.Cross);
        for (int i = 0; i <= 6; i++)
            _rainbow.GradientStops.Add(new GradientStop(Tone(60 * i), i / 6d));
    }

    private static Color Tone(double h) => Color.FromUInt32((uint)ColorSpace.FromHsv(h, 1, 1).Argb);

    private static LinearGradientBrush Horizontal() => new()
    {
        StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative)
    };

    public void Set(RgbColor color)
    {
        if (_hueDrag != null) return;
        var hsv = color.Hsv();
        if (hsv.S > 0) _h = hsv.H;
        _s = hsv.S;
        _v = hsv.V;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var fill = Horizontal();
        fill.GradientStops.Add(new GradientStop(Colors.White, 0));
        fill.GradientStops.Add(new GradientStop(Tone(_h), 1));
        var shade = new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Colors.Black, 1) }
        };
        var area = Area;
        context.DrawRectangle(fill, null, area, 9, 9);
        context.DrawRectangle(shade, null, area, 9, 9);
        context.DrawRectangle(_rainbow, null, Strip, 8, 8);
        void Marker(Point p)
        {
            context.DrawEllipse(null, Outline, p, 7, 7);
            context.DrawEllipse(null, Ring, p, 7, 7);
        }
        Marker(new Point(area.X + area.Width * _s, area.Y + area.Height * (1 - _v)));
        Marker(new Point(Strip.X + Strip.Width * _h / 360, Strip.Center.Y));
    }

    private void Pick(Point point)
    {
        double x = Math.Clamp((point.X - Area.X) / Area.Width, 0, 1);
        if (_hueDrag == true) _h = 360 * x;
        else
        {
            _s = x;
            _v = 1 - Math.Clamp((point.Y - Area.Y) / Area.Height, 0, 1);
        }
        InvalidateVisual();
        Picked?.Invoke(ColorSpace.FromHsv(_h, _s, _v));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var point = e.GetPosition(this);
        _hueDrag = point.Y > Area.Bottom + 8;
        e.Pointer.Capture(this);
        e.Handled = true;
        Pick(point);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_hueDrag != null) Pick(e.GetPosition(this));
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _hueDrag = null;
}
