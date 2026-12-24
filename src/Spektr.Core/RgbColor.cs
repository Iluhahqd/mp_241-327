using System.Globalization;

namespace Spektr.Core;

public readonly record struct RgbColor(byte Red, byte Green, byte Blue, byte Alpha = 255)
{
    public string Hex => $"#{Red:X2}{Green:X2}{Blue:X2}" + (Alpha == 255 ? "" : Alpha.ToString("X2"));
    public int Argb => Alpha << 24 | Red << 16 | Green << 8 | Blue;

    public static bool TryParseHex(string? text, out RgbColor color)
    {
        if (TryParse(text, out color)) return true;
        var value = text.AsSpan().Trim();
        if (value.StartsWith("#")) value = value[1..];
        if (value.Length != 8 || !uint.TryParse(value, NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out var rgba)) return false;
        color = new((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
        return true;
    }

    public static RgbColor Parse(string text) =>
        TryParseHex(text, out var color)
            ? color
            : throw new FormatException($"Недопустимый цвет «{text}». Используйте #RRGGBB или #RRGGBBAA.");

    public static bool TryParse(string? text, out RgbColor color)
    {
        var value = text.AsSpan().Trim();
        if (value.StartsWith("#"))
            value = value[1..];

        if (value.Length == 6 && uint.TryParse(value, NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out var rgb))
        {
            color = new RgbColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }

        color = default;
        return false;
    }

    internal RgbColor Blend(RgbColor next, double fraction)
    {
        if (fraction == 0) return this;
        // Интерполяция с учётом альфы не даёт ореола от прозрачной точки.
        double alpha = Alpha + (next.Alpha - Alpha) * fraction;
        double t = alpha == 0 ? fraction : next.Alpha * fraction / alpha;
        return new(Interpolate(Red, next.Red, t), Interpolate(Green, next.Green, t),
            Interpolate(Blue, next.Blue, t), Interpolate(Alpha, next.Alpha, fraction));
    }

    private static byte Interpolate(byte start, byte end, double fraction) =>
        (byte)Math.Round(start + (end - start) * fraction, MidpointRounding.AwayFromZero);
}
