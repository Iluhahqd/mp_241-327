using Avalonia;
using Avalonia.Media.Imaging;
using Spektr.Core;

namespace Spektr.Desktop;

public static class GradientImage
{
    public static void SavePng(Gradient gradient, Stream output)
    {
        // Для PNG берём ту же поверхность, что и для предпросмотра. Рамку и скругления убираем.
        var pixels = new PixelSize(1080, 1920);
        var size = new Size(pixels.Width, pixels.Height);
        var surface = new GradientSurface { Gradient = gradient, Radius = 0 };
        surface.Measure(size);
        surface.Arrange(new Rect(size));

        using var bitmap = new RenderTargetBitmap(pixels, new Vector(96, 96));
        bitmap.Render(surface);
        bitmap.Save(output);
    }
}
