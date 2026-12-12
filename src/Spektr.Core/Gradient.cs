using System.Collections.ObjectModel;

namespace Spektr.Core;

public sealed record ColorStop(RgbColor Color, int Position);

public readonly record struct GradientLine(double StartX, double StartY, double EndX, double EndY);

public sealed class Gradient
{
    public const int MinStops = 2;
    public const int MaxStops = 6;

    public Gradient(int angle, IEnumerable<ColorStop> stops)
    {
        if (angle is < 0 or > 360)
            throw new ArgumentOutOfRangeException(nameof(angle), "Угол должен быть от 0 до 360°.");
        ArgumentNullException.ThrowIfNull(stops);

        var ordered = stops.Take(MaxStops + 1).OrderBy(stop => stop.Position).ToArray();
        if (ordered.Length is < MinStops or > MaxStops)
            throw new ArgumentException($"Градиенту нужно от {MinStops} до {MaxStops} цветовых точек.", nameof(stops));
        if (ordered.Any(stop => stop.Position is < 0 or > 100))
            throw new ArgumentException("Позиция точки должна быть от 0 до 100%.", nameof(stops));

        Angle = angle == 360 ? 0 : angle;
        Stops = Array.AsReadOnly(ordered);
    }

    public int Angle { get; }
    public ReadOnlyCollection<ColorStop> Stops { get; }

    public Gradient WithAngle(int angle) => new(angle, Stops);

    public Gradient Reverse() => new(Angle, Stops.Reverse().Select(stop => stop with { Position = 100 - stop.Position }));

    public Gradient WithStop(int index, ColorStop stop)
    {
        var updated = Stops.ToArray();
        updated[index] = stop;
        return new Gradient(Angle, updated);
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
        return new Gradient(Angle, Stops.Append(new ColorStop(ColorAt(position), position)));
    }

    public Gradient RemoveStop(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Stops.Count);
        return new Gradient(Angle, Stops.Where((_, currentIndex) => currentIndex != index));
    }

    public RgbColor ColorAt(int position)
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
        return new GradientLine(width / 2 - x * halfSpan, height / 2 - y * halfSpan,
            width / 2 + x * halfSpan, height / 2 + y * halfSpan);
    }

    public bool HasSameValues(Gradient other) => Angle == other.Angle && Stops.SequenceEqual(other.Stops);
}
