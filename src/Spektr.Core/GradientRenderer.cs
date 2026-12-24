using System.Numerics;

namespace Spektr.Core;

// Координаты пикселей считаются от центра пикселя. Тот же расчёт используется
// в миниатюрах, полноразмерной картинке и каждом кадре анимации.
public static class GradientRenderer
{
    public static int[] Render(Gradient gradient, int width, int height, double time = 0,
        CancellationToken token = default, bool opaque = false)
    {
        var pixels = new int[checked(width * height)];
        RenderInto(gradient, width, height, pixels, time, token, opaque);
        return pixels;
    }

    public static void RenderInto(Gradient gradient, int width, int height, int[] pixels, double time,
        CancellationToken token, bool opaque)
    {
        token.ThrowIfCancellationRequested();
        if (width < 1 || height < 1 || pixels.Length != checked(width * height))
            throw new ArgumentException("Неверные размеры буфера.");
        var frame = new GradientFrame(gradient, width, height, time);
        void Row(int y)
        {
            token.ThrowIfCancellationRequested();
            int offset = y * width;
            for (int x = 0; x < width; x++)
            {
                int color = frame.At(x + .5f, y + .5f);
                pixels[offset + x] = opaque ? OnWhite(color) : color;
            }
        }
        if (pixels.Length < 40000)
        {
            for (int y = 0; y < height; y++) Row(y);
        }
        else Parallel.For(0, height, new ParallelOptions
        {
            CancellationToken = token, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
        }, Row);
    }

    public static int OnWhite(int color)
    {
        int a = color >>> 24;
        if (a == 255) return color;
        int Channel(int value) => 255 - ((255 - (value & 255)) * a + 127) / 255;
        return unchecked((int)0xff000000) | Channel(color >> 16) << 16 | Channel(color >> 8) << 8 | Channel(color);
    }
}

public sealed class GradientFrame
{
    private readonly Shape _shape;
    private readonly int[]? _ramp;
    private readonly NodeField? _field;
    private readonly float _centerX, _centerY, _sin, _cos, _length, _radius, _distortion, _phase, _scale;
    private readonly float _width, _height;
    private readonly Func<float, float, float> _coordinate;

    public GradientFrame(Gradient g, int width, int height, double time)
    {
        _shape = g.Shape;
        _width = width;
        _height = height;
        var m = g.Motion;
        _phase = (float)m.Phase(time);
        float amount = (float)m.Amplitude;
        float Swing(MotionKind kind) => m.Kind == kind || m.Kind == MotionKind.Combined ? amount : 0;
        float turn = Swing(MotionKind.Rotation);
        // Полный оборот и периодическое ускорение не оставляют скачка на шве.
        float rotation = turn == 0 ? 0 : _phase + (turn - .5f) * MathF.Sin(_phase);
        float angle = (_shape.Spatial ? 0 : g.Angle * MathF.PI / 180) + rotation;
        float shift = Swing(MotionKind.Orbit);
        if (_shape.Kind == GradientKind.Radial) shift += turn * .45f;
        _centerX = (float)_shape.CenterX * width + width * .24f * shift * MathF.Sin(_phase);
        _centerY = (float)_shape.CenterY * height + height * .15f * shift * (1 - MathF.Cos(_phase));
        float pulse = 1 + .65f * Swing(MotionKind.Pulse) * MathF.Sin(_phase);
        if (_shape.Kind == GradientKind.Conic) angle += .9f * (pulse - 1);
        (_sin, _cos) = MathF.SinCos(angle);
        _scale = (_shape.Spatial ? 1 : (float)_shape.Scale) * pulse;
        _length = Math.Max(1e-6f, (Math.Abs(_sin) * width + Math.Abs(_cos) * height) * _scale);
        _radius = Math.Min(width, height) * (float)_shape.Radius * _scale;
        _distortion = Math.Min(width, height) * .15f * Swing(MotionKind.Wave);
        if (_shape.Spatial)
        {
            _centerX += width * (.5f - (float)_shape.CenterX);
            _centerY += height * (.5f - (float)_shape.CenterY);
        }
        var animated = AnimateStops(g, _phase, Swing(MotionKind.Hue), Swing(MotionKind.Fade),
            Swing(MotionKind.Stops), Swing(MotionKind.Nodes));
        _coordinate = _shape.Kind switch
        {
            GradientKind.Linear => (u, _) => .5f + u / _length,
            GradientKind.Radial => (u, v) => Distance(u, v) / _radius,
            GradientKind.Mirror => (u, _) => Math.Abs(u) / _radius,
            GradientKind.Diamond => (u, v) => (Math.Abs(u) + Math.Abs(v)) / _radius,
            GradientKind.Conic => Azimuth,
            GradientKind.Spiral => (u, v) => Mod(Azimuth(u, v) + _shape.Turns * Distance(u, v) / _radius),
            GradientKind.Wave => (u, v) => .5f + u / _length +
                (float)_shape.Amplitude * MathF.Sin(MathF.Tau * (float)_shape.Frequency * v / _length),
            GradientKind.Mesh or GradientKind.Multiple => (_, _) => throw new InvalidOperationException(),
            _ => throw new ArgumentOutOfRangeException(nameof(g))
        };
        if (_shape.Spatial)
        {
            _field = new NodeField(animated.Nodes, animated.Colors, _shape);
            return;
        }
        int count = width * height < 40000 ? 512 : 8192;
        _ramp = new int[count + 1];
        double drift = Swing(MotionKind.Stops) * Math.Sin(_phase) * .18;
        double ripple = Swing(MotionKind.Nodes) * .07;
        for (int i = 0; i <= count; i++)
        {
            double p = i / (double)count;
            // Обратное отображение двух половин шкалы исключает скачки на целых процентах.
            double t = p <= .5 + drift ? (p - .4 * drift) / (1 + 1.2 * drift)
                : (p - 1.6 * drift) / (1 - 1.2 * drift);
            // На одномерной шкале соседние узлы смещаются в разные стороны.
            t += ripple * (Math.Sin(Math.Tau * t + _phase) - Math.Sin(Math.Tau * t));
            _ramp[i] = animated.Ramp.ColorAt(100 * t).Argb;
        }
    }

    private static (Gradient Ramp, Vector2[] Nodes, RgbColor[] Colors) AnimateStops(
        Gradient g, float phase, float hue, float fade, float drift, float orbit)
    {
        var nodes = new Vector2[g.Stops.Count];
        var colors = new RgbColor[nodes.Length];
        var stops = new ColorStop[nodes.Length];
        for (int i = 0; i < stops.Length; i++)
        {
            var stop = g.Stops[i];
            float offset = MathF.Tau * i / stops.Length;
            float dx = MathF.Sin(phase + offset) - MathF.Sin(offset);
            float dy = MathF.Cos(phase + offset) - MathF.Cos(offset);
            var (x, y) = g.Node(i);
            float radial = drift * MathF.Sin(phase) * .5f;
            nodes[i] = Vector2.Clamp(new((float)x + orbit * dx * .15f + ((float)x - .5f) * radial,
                (float)y + orbit * dy * .15f + ((float)y - .5f) * radial),
                Vector2.Zero, Vector2.One);
            var color = stop.Color;
            if (hue > 0)
            {
                var hsv = color.Hsv();
                color = ColorSpace.FromHsv(hsv.H + 175 * hue * Math.Sin(phase), hsv.S, hsv.V, color.Alpha);
            }
            if (fade > 0) color = color with
            {
                Alpha = (byte)Math.Round(color.Alpha * (1 - fade * Math.Pow(Math.Sin((i + 1) * phase / 2), 2)))
            };
            colors[i] = color;
            stops[i] = stop with { Color = color };
        }
        return (g.WithStops(stops), nodes, colors);
    }

    private static float Distance(float x, float y) => MathF.Sqrt(x * x + y * y);
    private static float Mod(float t) => t - MathF.Floor(t);
    private static float Azimuth(float u, float v) => Mod(MathF.Atan2(v, u) / MathF.Tau);

    public float Position(float x, float y)
    {
        x -= _centerX;
        y -= _centerY;
        if (_distortion != 0)
        {
            float k = y * MathF.Tau * 2 / _height;
            x += _distortion * (MathF.Sin(k + _phase) - MathF.Sin(k));
        }
        float u = x * _sin - y * _cos, v = x * _cos + y * _sin;

        float p = _coordinate(u, v);
        if (_shape.Repeat > 1) p = Mod(p * _shape.Repeat);
        if (_shape.Inverse) p = 1 - p;
        return Math.Clamp(p, 0, 1);
    }

    public int At(float x, float y)
    {
        if (_field != null)
        {
            x -= _centerX;
            y -= _centerY;
            if (_distortion != 0)
            {
                float k = y * MathF.Tau * 2 / _height;
                x += _distortion * (MathF.Sin(k + _phase) - MathF.Sin(k));
            }
            float u = x * _sin - y * _cos, v = x * _cos + y * _sin;
            return _field.At(new(.5f + v / (_width * _scale), .5f - u / (_height * _scale)));
        }
        int last = _ramp!.Length - 1;
        return _ramp[(int)(Position(x, y) * last + .5f)];
    }
}
