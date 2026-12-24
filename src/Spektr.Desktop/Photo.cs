using SkiaSharp;
using Spektr.Core;

namespace Spektr.Desktop;

internal sealed class Photo(int width, int height, RgbColor[] pixels)
{
    public int Width => width;
    public int Height => height;

    public static Photo Decode(Stream stream, CancellationToken token)
    {
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Формат изображения не поддерживается.");
        var info = codec.Info;
        float factor = Math.Min(1, 1440f / Math.Max(info.Width, info.Height));
        var size = codec.GetScaledDimensions(factor);
        if ((long)size.Width * size.Height > 64_000_000 || size.Width < 1 || size.Height < 1)
            throw new InvalidDataException("Изображение слишком велико. Выберите файл меньшего размера.");
        token.ThrowIfCancellationRequested();
        using var source = SKBitmap.Decode(codec, new SKImageInfo(size.Width, size.Height,
            SKColorType.Bgra8888, SKAlphaType.Unpremul)) ?? throw new InvalidDataException("Не удалось прочесть изображение.");
        var orientation = codec.EncodedOrigin;
        bool swap = (int)orientation >= 5;
        int w = Math.Max(1, (int)Math.Round(info.Width * factor));
        int h = Math.Max(1, (int)Math.Round(info.Height * factor));
        var result = new RgbColor[w * h];
        // Приводим координаты фото с телефона к ориентации EXIF. Берём исходный
        // пиксель, чтобы на границах однотонных областей не возникали новые оттенки.
        for (int y = 0; y < h; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < w; x++)
            {
                var (u, v) = orientation switch
                {
                    SKEncodedOrigin.TopRight => (w - 1 - x, y),
                    SKEncodedOrigin.BottomRight => (w - 1 - x, h - 1 - y),
                    SKEncodedOrigin.BottomLeft => (x, h - 1 - y),
                    SKEncodedOrigin.LeftTop => (y, x),
                    SKEncodedOrigin.RightTop => (h - 1 - y, x),
                    SKEncodedOrigin.RightBottom => (h - 1 - y, w - 1 - x),
                    SKEncodedOrigin.LeftBottom => (y, w - 1 - x),
                    _ => (x, y)
                };
                var c = source.GetPixel((int)((x + .5) * size.Width / w), (int)((y + .5) * size.Height / h));
                result[v * (swap ? h : w) + u] = new(c.Red, c.Green, c.Blue, c.Alpha);
            }
        }
        return new(swap ? h : w, swap ? w : h, result);
    }

    public RgbColor At(double x, double y) => pixels[Math.Clamp((int)(x * width), 0, width - 1) +
        width * Math.Clamp((int)(y * height), 0, height - 1)];

    public IEnumerable<RgbColor> Samples()
    {
        int w = Math.Min(192, width), h = Math.Min(192, height);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            yield return At((x + .5) / w, (y + .5) / h);
    }

    public Avalonia.Media.Imaging.WriteableBitmap Preview()
    {
        var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new(width, height), new(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Unpremul);
        using var frame = bitmap.Lock();
        var row = new int[width];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++) row[x] = pixels[y * width + x].Argb;
            System.Runtime.InteropServices.Marshal.Copy(row, 0, frame.Address + frame.RowBytes * y, width);
        }
        return bitmap;
    }
}
