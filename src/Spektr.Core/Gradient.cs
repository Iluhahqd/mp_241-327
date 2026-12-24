using System.Collections.ObjectModel;

namespace Spektr.Core;

public sealed record ColorStop(RgbColor Color, int Position, double? X = null, double? Y = null, bool Locked = false);

public readonly record struct GradientLine(double StartX, double StartY, double EndX, double EndY);

public sealed class Gradient
{
    public const int MinStops = 2;
    public const int MaxStops = 16;

    public Gradient(int angle, IEnumerable<ColorStop> stops, Shape? shape = null, Motion? motion = null)
    {
        if (angle is < 0 or > 360)
            throw new ArgumentOutOfRangeException(nameof(angle), "Угол должен быть от 0 до 360°.");
        ArgumentNullException.ThrowIfNull(stops);

        var ordered = stops.Take(MaxStops + 1).OrderBy(stop => stop.Position).ToArray();
        if (ordered.Length is < MinStops or > MaxStops)
            throw new ArgumentException($"Градиенту нужно от {MinStops} до {MaxStops} цветовых точек.", nameof(stops));
        if (ordered.Any(stop => stop.Position is < 0 or > 100))
            throw new ArgumentException("Позиция точки должна быть от 0 до 100%.", nameof(stops));

        Shape = shape ?? new();
        Motion = motion ?? new();
        Motion.Validate();
        Shape.Validate();
        if (ordered.Any(s => s.X.HasValue != s.Y.HasValue || s.X is { } x &&
                (!Shape.Valid(x, 0, 1) || !Shape.Valid(s.Y!.Value, 0, 1))))
            throw new ArgumentException("Координаты узла должны лежать в пределах холста.");
        Angle = angle == 360 ? 0 : angle;
        Stops = Array.AsReadOnly(ordered);
    }

    public int Angle { get; }
    public ReadOnlyCollection<ColorStop> Stops { get; }

    public Shape Shape { get; }
    public Motion Motion { get; }

    public Gradient WithAngle(int angle) => new(angle, Stops, Shape, Motion);
    public Gradient WithMotion(Motion motion) => new(Angle, Stops, Shape, motion);
    public Gradient WithShape(Shape shape) => new(Angle, Stops, shape, Motion);
    public Gradient WithStops(IEnumerable<ColorStop> stops) => new(Angle, stops, Shape, Motion);
    public Gradient Distribute() => WithStops(Stops.Select((s, i) => s with { Position = Percent(i, Stops.Count) }));
    public Gradient WithPalette(IReadOnlyList<RgbColor> colors) =>
        WithStops(colors.Select((color, i) => new ColorStop(color, Percent(i, colors.Count))));
    public static int Percent(int index, int count) => (int)Math.Round(100d * index / (count - 1));

    public (double X, double Y) Node(int i)
    {
        if (Stops[i].X is { } x) return (x, Stops[i].Y!.Value);
        if (Stops.Count == 2) return i == 0 ? (.22, .25) : (.78, .75);
        double a = Math.Tau * i / Stops.Count - 2.3;
        return (.5 + .41 * Math.Cos(a), .5 + .41 * Math.Sin(a));
    }

    public Gradient Randomize(Random random)
    {
        double hue = random.Next(360);
        return WithStops(Stops.Select((s, i) => s.Locked ? s : s with
        {
            Color = ColorSpace.FromHsv(hue + i * 57 + random.Next(-17, 18),
                .45 + random.NextDouble() * .48, .64 + random.NextDouble() * .36, s.Color.Alpha)
        })).WithAngle(random.Next(360));
    }

    public Gradient Reverse() => WithStops(Stops.Reverse().Select((stop, i) => stop with
    {
        Position = 100 - stop.Position, X = Stops[i].X, Y = Stops[i].Y
    }));

    public Gradient WithStop(int index, ColorStop stop)
    {
        var updated = Stops.ToArray();
        updated[index] = stop;
        return WithStops(updated);
    }

    // Вставляем точку посередине самого длинного участка, сохраняя его цвет.
    public Gradient AddStop()
    {
        var first = Stops[0];
        var last = Stops[^1];
        var start = 0;
        var end = first.Position;

        for (var index = 1; index < Stops.Count; index++)
        {
            var left = Stops[index - 1].Position;
            var right = Stops[index].Position;
            if (right - left > end - start)
                (start, end) = (left, right);
        }

        if (100 - last.Position > end - start)
            (start, end) = (last.Position, 100);

        var position = (start + end) / 2;
        return WithStops(Stops.Append(new ColorStop(ColorAt(position), position)));
    }

    public Gradient RemoveStop(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Stops.Count);
        return WithStops(Stops.Where((_, currentIndex) => currentIndex != index));
    }

    public RgbColor ColorAt(double position)
    {
        var first = Stops[0];
        if (position < first.Position)
            return first.Color;

        for (var index = 1; index < Stops.Count; index++)
        {
            var end = Stops[index];
            if (position >= end.Position)
                continue;

            // Доля пути от левой точки до правой определяет вклад каждого цвета.
            var start = Stops[index - 1];
            return start.Color.Blend(end.Color,
                (position - start.Position) / (double)(end.Position - start.Position));
        }

        return Stops[^1].Color;
    }

    public (double X, double Y) Direction
    {
        get
        {
            var radians = Angle * Math.PI / 180;
            return (Math.Sin(radians), -Math.Cos(radians));
        }
    }

    // Проекция ширины и высоты на направление градиента даёт длину линии в CSS.
    public GradientLine GetLine(double width, double height)
    {
        var (x, y) = Direction;
        var halfSpan = (Math.Abs(x) * width + Math.Abs(y) * height) / 2;
        halfSpan *= Shape.Scale;
        double cx = width * Shape.CenterX, cy = height * Shape.CenterY;
        return new GradientLine(cx - x * halfSpan, cy - y * halfSpan, cx + x * halfSpan, cy + y * halfSpan);
    }

    public bool HasSameValues(Gradient other) => Angle == other.Angle && Shape == other.Shape && Motion == other.Motion && Stops.SequenceEqual(other.Stops);
}
