using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Spektr.Core;

namespace Spektr.Desktop;

public sealed class GradientSurface : Control
{
    public static readonly StyledProperty<Gradient> GradientProperty =
        AvaloniaProperty.Register<GradientSurface, Gradient>(nameof(Gradient), GradientPresets.Default);
    public static readonly StyledProperty<double> RadiusProperty =
        AvaloniaProperty.Register<GradientSurface, double>(nameof(Radius), 9);
    public static readonly StyledProperty<bool> HorizontalRampProperty =
        AvaloniaProperty.Register<GradientSurface, bool>(nameof(HorizontalRamp));
    public static readonly StyledProperty<bool> InteractiveProperty =
        AvaloniaProperty.Register<GradientSurface, bool>(nameof(Interactive));

    public Gradient Gradient { get => GetValue(GradientProperty); set => SetValue(GradientProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public bool HorizontalRamp { get => GetValue(HorizontalRampProperty); set => SetValue(HorizontalRampProperty, value); }
    public bool Interactive { get => GetValue(InteractiveProperty); set => SetValue(InteractiveProperty, value); }
    public event Action<Gradient, int, bool>? Edit;
    public event Action<int>? Pick;
    public event Action<int>? EditColor;
    public bool Guides { get; set; } = true;
    internal bool Opaque { get; set; }
    public int Selected { get; set; }
    public double Time { get; private set; }
    public bool Playing { get; private set; }
    private WriteableBitmap? _bitmap;
    private CancellationTokenSource? _pending;
    private (Gradient Gradient, int W, int H, double Time, bool Opaque)? _request;
    private int? _drag;
    private bool _moved;
    private Point _anchor;
    private double _factor;
    internal bool Adjusting { get; set; }
    private static readonly IBrush Light = Brush.Parse("#FAFAFC"), Grey = Brush.Parse("#D8DAE2");
    private static readonly Pen Guide = new(Brush.Parse("#E6FFFFFF"), 1.4);
    private static readonly Pen Outline = new(Brush.Parse("#660E1020"), 3);
    private static readonly Pen Edge = new(Brushes.White, 2.2);

    static GradientSurface() => AffectsRender<GradientSurface>(GradientProperty, RadiusProperty, HorizontalRampProperty, InteractiveProperty);

    public void Seek(double time, bool playing)
    {
        Time = time;
        Playing = playing;
        InvalidateVisual();
    }

    private Rect Area => HorizontalRamp && Interactive ? new Rect(12, 9, Math.Max(1, Bounds.Width - 24), Bounds.Height - 18)
        : new Rect(Bounds.Size);

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width < 1 || Bounds.Height < (HorizontalRamp && Interactive ? 20 : 1)) return;
        var area = Area;
        var g = Gradient;
        using (context.PushClip(new RoundedRect(area, Radius)))
        {
            if (g.Stops.Any(s => s.Color.Alpha < 255) || Time > 0 && g.Motion.Kind is MotionKind.Fade or MotionKind.Combined)
            {
                context.FillRectangle(Light, area);
                for (int y = 0; y < area.Height; y += 12)
                for (int x = y % 24 == 0 ? 0 : 12; x < area.Width; x += 24)
                    context.FillRectangle(Grey, new Rect(area.X + x, area.Y + y, 12, 12));
            }
            if (HorizontalRamp)
            {
                var brush = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
                foreach (var stop in g.Stops)
                    brush.GradientStops.Add(new GradientStop(Color.FromUInt32((uint)stop.Color.Argb), stop.Position / 100d));
                context.FillRectangle(brush, area);
            }
            else
            {
                RequestFrame(area.Size);
                if (_bitmap != null) context.DrawImage(_bitmap, area);
            }
        }
        if (!Interactive || !HorizontalRamp && (!Guides || Playing || Time != 0)) return;
        var points = Handles();
        if (!HorizontalRamp && !g.Shape.Spatial)
        {
            var start = points.GetValueOrDefault(-2, points[-1]);
            context.DrawLine(Outline, start, points[-3]);
            context.DrawLine(Guide, start, points[-3]);
        }
        foreach (var (index, point) in points.OrderBy(p => p.Key == Selected))
        {
            IBrush brush = index >= 0 ? new SolidColorBrush(Color.FromUInt32((uint)g.Stops[index].Color.Argb)) : Brushes.White;
            double radius = index == Selected ? 10 : index < 0 ? 6 : 8;
            context.DrawEllipse(brush, Outline, point, radius + 1, radius + 1);
            context.DrawEllipse(brush, Edge, point, radius, radius);
            if (index < 0) context.DrawEllipse(Brushes.Black, null, point, index == -1 ? 3 : 2, index == -1 ? 3 : 2);
            if (index == Selected) context.DrawEllipse(null, Edge, point, 13, 13);
        }
    }

    private async void RequestFrame(Size size)
    {
        // При воспроизведении пропускаем опоздавшие кадры, а не накапливаем их в очереди.
        if (Playing && _pending != null && _request?.Gradient == Gradient) return;
        double budget = Playing || Adjusting || _drag != null ? 190000 : 1400000;
        double ratio = Math.Min(1.4, Math.Sqrt(budget / (size.Width * size.Height)));
        int w = Math.Max(1, (int)(size.Width * ratio)), h = Math.Max(1, (int)(size.Height * ratio));
        var request = (Gradient, w, h, Time, Opaque);
        if (_request == request) return;
        _request = request;
        _pending?.Cancel();
        using var source = new CancellationTokenSource();
        _pending = source;
        try
        {
            var token = source.Token;
            if (_bitmap == null && w * h > 50000)
            {
                int smallW = Math.Max(1, w / 5), smallH = Math.Max(1, h / 5);
                Paint(GradientRenderer.Render(request.Gradient, smallW, smallH, request.Time, token, request.Opaque), smallW, smallH);
            }
            int[] Draw() => GradientRenderer.Render(request.Gradient, w, h, request.Time, token, request.Opaque);
            bool background = w * h > 50000;
            var pixels = background ? await Task.Run(Draw, token) : Draw();
            if (token.IsCancellationRequested) return;
            Paint(pixels, w, h);
            if (background) InvalidateVisual();
        }
        catch (OperationCanceledException) { }
        finally { if (_pending == source) _pending = null; }
    }

    private void Paint(int[] pixels, int width, int height)
    {
        var size = new PixelSize(width, height);
        if (_bitmap?.PixelSize != size)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        }
        using var frame = _bitmap.Lock();
        for (int y = 0; y < height; y++) Marshal.Copy(pixels, y * width, frame.Address + frame.RowBytes * y, width);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _pending?.Cancel();
        _request = null;
        _bitmap?.Dispose();
        _bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }

    // -1 — центр, -2 и -3 — направляющие начала и конца. Неотрицательные ключи — узлы.
    internal Dictionary<int, Point> Handles()
    {
        var a = Area;
        var g = Gradient;
        Dictionary<int, Point> points = [];
        if (HorizontalRamp || g.Shape.Spatial)
        {
            for (int i = 0; i < g.Stops.Count; i++)
            {
                var n = g.Node(i);
                points[i] = HorizontalRamp ? new Point(a.Left + a.Width * g.Stops[i].Position / 100, a.Center.Y)
                    : new Point(a.Width * n.X, a.Height * n.Y);
            }
            return points;
        }
        var s = g.Shape;
        var center = points[-1] = new Point(s.CenterX * a.Width, s.CenterY * a.Height);
        var (x, y) = g.Direction;
        double span = (Math.Abs(x) * a.Width + Math.Abs(y) * a.Height) * s.Scale / 2;
        bool line = s.Kind is GradientKind.Linear or GradientKind.Wave;
        double length = line ? span : s.Kind == GradientKind.Conic ? Math.Min(a.Width, a.Height) * .35 :
            Math.Min(a.Width, a.Height) * s.Radius * s.Scale;
        double fit = Math.Min(a.Width / Math.Max(.001, Math.Abs(x)), a.Height / Math.Max(.001, Math.Abs(y))) * .42;
        double factor = Math.Min(1, fit / length);
        if (_drag == null) _factor = factor;
        var delta = new Point(x * length * _factor, y * length * _factor);
        points[-3] = center + delta;
        if (line) points[-2] = center - delta;
        return points;
    }

    private static double Squared(Point v) => v.X * v.X + v.Y * v.Y;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!Interactive || !HorizontalRamp && !Guides) return;
        var p = e.GetPosition(this);
        var handles = Handles();
        var nearest = handles.MinBy(k => Squared(k.Value - p));
        if (Squared(nearest.Value - p) < 18 * 18)
        {
            if (nearest.Key >= 0)
            {
                Pick?.Invoke(nearest.Key);
                if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && Gradient.Stops.Count > 2)
                {
                    Edit?.Invoke(Gradient.RemoveStop(nearest.Key), 0, false);
                    return;
                }
                if (e.ClickCount > 1) { EditColor?.Invoke(nearest.Key); return; }
            }
            _drag = nearest.Key;
            _anchor = handles.GetValueOrDefault(nearest.Key == -2 ? -3 : -2, handles.GetValueOrDefault(-1));
        }
        else if ((HorizontalRamp || e.ClickCount > 1) && Gradient.Stops.Count < Gradient.MaxStops)
        {
            var a = Area;
            var g = Gradient;
            var fraction = HorizontalRamp ? Math.Clamp((p.X - a.X) / a.Width, 0, 1) :
                g.Shape.Spatial ? .5 : new GradientFrame(g, (int)a.Width, (int)a.Height, 0).Position((float)p.X, (float)p.Y);
            int position = (int)Math.Round(100 * fraction);
            var stop = new ColorStop(g.ColorAt(position), position);
            if (g.Shape.Spatial && !HorizontalRamp)
                stop = stop with { X = p.X / a.Width, Y = p.Y / a.Height };
            var expanded = g.WithStops(g.Stops.Append(stop));
            _drag = expanded.Stops.ToList().FindIndex(s => ReferenceEquals(s, stop));
            Edit?.Invoke(expanded, _drag.Value, false);
        }
        else return;
        _moved = false;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_drag is not { } index) return;
        var a = Area;
        var p = e.GetPosition(this);
        var g = Gradient;
        var s = g.Shape;
        double x = Math.Clamp((p.X - a.Left) / a.Width, 0, 1), y = Math.Clamp((p.Y - a.Top) / a.Height, 0, 1);
        if (index >= 0)
        {
            if (index >= g.Stops.Count) return;
            var node = g.Stops[index];
            var stop = HorizontalRamp ? node with { Position = (int)Math.Round(x * 100) } : node with { X = x, Y = y };
            var changed = g.WithStop(index, stop);
            _drag = changed.Stops.ToList().FindIndex(item => ReferenceEquals(item, stop));
            Edit?.Invoke(changed, _drag.Value, _moved);
        }
        else if (index == -1) Edit?.Invoke(g.WithShape(s with { CenterX = x, CenterY = y }), Selected, _moved);
        else
        {
            bool line = s.Kind is GradientKind.Linear or GradientKind.Wave;
            var v = index == -2 ? _anchor - p : p - _anchor;
            if (Squared(v) < 64) return;
            int angle = ((int)Math.Round(Math.Atan2(v.X, -v.Y) * 180 / Math.PI) + 360) % 360;
            if (line)
            {
                double length = Math.Sqrt(Squared(v));
                var center = (p + _anchor) / 2;
                s = s with { CenterX = Math.Clamp(center.X / a.Width, 0, 1), CenterY = Math.Clamp(center.Y / a.Height, 0, 1),
                    Scale = Math.Clamp(length * length / (_factor * (Math.Abs(v.X) * a.Width + Math.Abs(v.Y) * a.Height)), .05, 5) };
            }
            else if (s.Kind != GradientKind.Conic)
                s = s with { Radius = Math.Clamp(Math.Sqrt(Squared(v)) / (_factor * Math.Min(a.Width, a.Height) * s.Scale), .02, 3) };
            Edit?.Invoke(g.WithAngle(angle).WithShape(s), Selected, _moved);
        }
        _moved |= !g.HasSameValues(Gradient);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_drag != null) e.Pointer.Capture(null);
        _drag = null;
        InvalidateVisual();
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _drag = null;
}
