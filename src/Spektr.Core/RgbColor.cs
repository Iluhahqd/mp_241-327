using System.Globalization;

namespace Spektr.Core;

public readonly record struct RgbColor(byte Red, byte Green, byte Blue)
{
    public string Hex => $"#{Red:X2}{Green:X2}{Blue:X2}";

    public static RgbColor Parse(string text) =>
        TryParse(text, out var color)
            ? color
            : throw new FormatException($"Недопустимый цвет «{text}». Используйте #RRGGBB.");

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

    internal RgbColor Blend(RgbColor next, double fraction) =>
        new(Interpolate(Red, next.Red, fraction), Interpolate(Green, next.Green, fraction),
            Interpolate(Blue, next.Blue, fraction));

    private static byte Interpolate(byte start, byte end, double fraction) =>
        (byte)Math.Round(start + (end - start) * fraction, MidpointRounding.AwayFromZero);
}
