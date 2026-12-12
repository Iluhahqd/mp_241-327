namespace Spektr.Core;

// Относительная яркость фона и контраст чёрного и белого текста по WCAG 2.
public sealed record ColorSample(RgbColor Color)
{
    public double Luminance => 0.2126 * Linear(Color.Red) + 0.7152 * Linear(Color.Green) + 0.0722 * Linear(Color.Blue);
    public double BlackContrast => (Luminance + 0.05) / 0.05;
    public double WhiteContrast => 1.05 / (Luminance + 0.05);
    public bool PreferBlack => BlackContrast >= WhiteContrast;
    public double BestContrast => Math.Max(BlackContrast, WhiteContrast);

    private static double Linear(byte channel)
    {
        var value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
