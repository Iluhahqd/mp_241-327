using System.Numerics;

namespace Spektr.Core;

public sealed record PhotoColor(RgbColor Color, double Share);
public enum PaletteOrder { Prevalence, Brightness, Hue }

public static class PhotoPalette
{
    public static PhotoColor[] Sort(IEnumerable<PhotoColor> palette, PaletteOrder order) => order switch
    {
        PaletteOrder.Brightness => palette.OrderBy(p => new ColorSample(p.Color).Luminance).ToArray(),
        PaletteOrder.Hue => palette.OrderBy(p => p.Color.Hsv().H).ToArray(),
        _ => palette.OrderByDescending(p => p.Share).ToArray()
    };

    public static PhotoColor[] Extract(IEnumerable<RgbColor> pixels, int count, int seed = 0, CancellationToken token = default)
    {
        if (count is < 2 or > 10) throw new ArgumentOutOfRangeException(nameof(count));
        // Одинаковые пиксели участвуют один раз с весом, пропорциональным суммарной непрозрачности.
        Dictionary<Vector3, double> histogram = [];
        foreach (var c in pixels)
        {
            token.ThrowIfCancellationRequested();
            if (c.Alpha != 0) histogram[c.Rgb()] = histogram.GetValueOrDefault(c.Rgb()) + c.Alpha / 255d;
        }
        if (histogram.Count == 0) throw new InvalidDataException("На фотографии нет видимых пикселей.");
        count = Math.Min(count, histogram.Count);
        var data = histogram.Keys.ToArray();
        var weights = histogram.Values.ToArray();
        var centers = new Vector3[count];
        var random = new Random(seed);
        var distances = Enumerable.Repeat(double.PositiveInfinity, data.Length).ToArray();
        centers[0] = seed == 0 ? histogram.MaxBy(p => p.Value).Key : data[random.Next(data.Length)];
        // K-Means++ выбирает следующий центр с учётом расстояния до ближайшего из уже выбранных.
        for (int j = 1; j < count; j++)
        {
            double sum = 0;
            for (int i = 0; i < data.Length; i++)
            {
                distances[i] = Math.Min(distances[i], Vector3.DistanceSquared(data[i], centers[j - 1]) * weights[i]);
                sum += distances[i];
            }
            double target = random.NextDouble() * sum;
            int k = 0;
            while (k < data.Length - 1 && (target -= distances[k]) >= 0) k++;
            centers[j] = data[k];
        }

        var masses = new double[count];
        var totals = new Vector3[count];
        for (int step = 0; step < 32; step++)
        {
            token.ThrowIfCancellationRequested();
            Array.Clear(masses);
            Array.Clear(totals);
            for (int i = 0; i < data.Length; i++)
            {
                float min = float.PositiveInfinity;
                int cluster = 0;
                for (int j = 0; j < count; j++)
                {
                    float d = Vector3.DistanceSquared(centers[j], data[i]);
                    if (d < min) (min, cluster) = (d, j);
                }
                totals[cluster] += data[i] * (float)weights[i];
                masses[cluster] += weights[i];
            }
            float shift = 0;
            for (int j = 0; j < count; j++)
            {
                if (masses[j] == 0) continue;
                var next = totals[j] / (float)masses[j];
                shift = Math.Max(shift, Vector3.DistanceSquared(next, centers[j]));
                centers[j] = next;
            }
            if (shift < .01f) break;
        }
        double total = masses.Sum();
        return Sort(centers.Select((c, i) => new PhotoColor(ColorSpace.FromRgb(c), masses[i] / total))
            .Where(p => p.Share > 0).GroupBy(p => p.Color).Select(g => new PhotoColor(g.Key, g.Sum(p => p.Share))),
            PaletteOrder.Prevalence);
    }
}
