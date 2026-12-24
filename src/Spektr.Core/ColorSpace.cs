using System.Numerics;

namespace Spektr.Core;

public enum Harmony { Complementary, Analogous, Triad, Monochrome, Tetrad }

public static class ColorSpace
{
    public static Vector3 Rgb(this RgbColor c) => new(c.Red, c.Green, c.Blue);

    public static RgbColor FromRgb(Vector3 v, byte alpha = 255) =>
        new(Channel(v.X), Channel(v.Y), Channel(v.Z), alpha);

    private static byte Channel(float f) => (byte)Math.Clamp((int)(f + .5f), 0, 255);

    // Угол в градусах, насыщенность, яркость и светлота в долях единицы.
    public static (double H, double S, double V) Hsv(this RgbColor c)
    {
        double r = c.Red / 255d, g = c.Green / 255d, b = c.Blue / 255d;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        if (d == 0) return (0, 0, max);
        double h = max == r ? (g - b) / d : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((60 * h + 360) % 360, d / max, max);
    }

    public static (double H, double S, double L) Hsl(this RgbColor c)
    {
        var (h, s, v) = c.Hsv();
        var l = v * (1 - s / 2);
        return (h, l is 0 or 1 ? 0 : (v - l) / Math.Min(l, 1 - l), l);
    }

    public static RgbColor FromHsv(double h, double s, double v, byte alpha = 255)
    {
        double hue = ((h % 360) + 360) % 360 / 60;
        byte Component(int offset)
        {
            double k = (hue + offset) % 6;
            return Channel((float)(255 * v * (1 - s * Math.Clamp(Math.Min(k, 4 - k), 0, 1))));
        }
        return new(Component(5), Component(3), Component(1), alpha);
    }

    public static RgbColor FromHsl(double h, double s, double l, byte alpha = 255)
    {
        var v = l + s * Math.Min(l, 1 - l);
        return FromHsv(h, v == 0 ? 0 : 2 * (1 - l / v), v, alpha);
    }

    public static RgbColor[] Palette(this RgbColor source, Harmony kind)
    {
        var (h, s, l) = source.Hsl();
        if (kind == Harmony.Monochrome)
            return new[] { .14, .32, .51, .71, .9 }.Select(light => FromHsl(h, s, light, source.Alpha)).ToArray();
        int[] shifts = kind switch
        {
            Harmony.Complementary => [0, 180], Harmony.Analogous => [-35, 0, 35],
            Harmony.Triad => [0, 120, 240], _ => [0, 90, 180, 270]
        };
        return shifts.Select(angle => angle == 0 ? source :
            FromHsl(h + angle, Math.Max(.42, s), Math.Clamp(l, .25, .8), source.Alpha)).ToArray();
    }
}
