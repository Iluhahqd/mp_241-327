using System.Diagnostics;
using SkiaSharp;
using Spektr.Core;
using Spektr.Desktop;
using Xunit;

namespace Spektr.Tests;

public sealed class StudioTests : IDisposable
{
    private static Gradient Iris => GradientPresets.Default;
    private readonly string _folder = Directory.CreateTempSubdirectory("spektr-test-").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void EveryShapeAndEffectRendersItsOwnSeamlessCycle()
    {
        var shapes = new List<int[]>();
        foreach (var kind in Enum.GetValues<GradientKind>())
        {
            var g = Iris.WithShape(new Shape(kind));
            var start = GradientRenderer.Render(g, 71, 43);
            Assert.DoesNotContain(shapes, frame => frame.SequenceEqual(start));
            shapes.Add(start);
            var effects = new List<int[]>();
            foreach (var motion in Enum.GetValues<MotionKind>())
            {
                var moving = g.WithMotion(new Motion(motion, Duration: 3, Speed: 1.5, Backward: true));
                Assert.Equal(start, GradientRenderer.Render(moving, 71, 43, 0));
                Assert.Equal(start, GradientRenderer.Render(moving, 71, 43, moving.Motion.CycleSeconds));
                var mid = GradientRenderer.Render(moving, 71, 43, .56);
                Assert.False(start.SequenceEqual(mid), $"{kind} / {motion}");
                Assert.DoesNotContain(effects, frame => frame.SequenceEqual(mid));
                effects.Add(mid);
            }
        }
        Assert.Equal(9, shapes.Count);
    }

    [Fact]
    public void AlphaMeshAndColorSpacesPreserveTheExpectedColors()
    {
        var a = RgbColor.Parse("#ff000000");
        var b = RgbColor.Parse("#0000FF");
        var g = Iris.WithPalette([a, b]).WithAngle(90);
        Assert.Equal("#0000FF80", g.ColorAt(50).Hex);
        Assert.Equal(unchecked((int)0xff7f7fff), GradientRenderer.OnWhite(g.ColorAt(50).Argb));
        var mesh = new Gradient(0, [new(b, 0, .25, .25), new(new(255, 0, 0), 50, .75, .25),
            new(new(0, 255, 0), 100, .5, .75)], new(GradientKind.Mesh));
        var field = new GradientFrame(mesh, 100, 100, 0);
        Assert.Equal(b.Argb, field.At(25, 25));
        var far = new Gradient(0, [new(b, 0, 0, 0), new(b, 100, .02, .02)], new(GradientKind.Multiple, Blending: 0));
        Assert.Equal(b.Argb, new GradientFrame(far, 300, 300, 0).At(299, 299));
        Assert.Equal("#FFFFFF", new ColorSample(a).OnWhite.Hex);
        int middle = field.At(50, 25);
        Assert.InRange(middle & 255, 126, 129);
        Assert.InRange(middle >> 16 & 255, 126, 129);
        foreach (var color in Iris.Stops.Select(s => s.Color).Append(b).Append(new(136, 136, 136, 49)))
        {
            var hsv = color.Hsv();
            var hsl = color.Hsl();
            Assert.Equal(color, ColorSpace.FromHsv(hsv.H, hsv.S, hsv.V, color.Alpha));
            Assert.Equal(color, ColorSpace.FromHsl(hsl.H, hsl.S, hsl.L, color.Alpha));
            foreach (var harmony in Enum.GetValues<Harmony>())
                Assert.InRange(color.Palette(harmony).Length, 2, 6);
        }
    }

    [Fact]
    public async Task LegacyFilesAndAllExpandedFieldsRoundTrip()
    {
        var path = Path.Combine(_folder, "пример.spektr.json");
        await File.WriteAllTextAsync(path, """
            {"version":1,"angle":75,"stops":[{"position":0,"color":"#000000"},{"position":100,"color":"#FFFFFF"}]}
            """);
        var g = await GradientFile.LoadAsync(path);
        Assert.Equal(new Shape(), g.Shape);
        for (int i = 2; i < 16; i++) g = g.AddStop();
        g = g.WithStop(0, new(RgbColor.Parse("#FF00FF17"), 0, .1, .9, true))
            .WithShape(new(GradientKind.Multiple, Blending: .28)).WithMotion(new(MotionKind.Nodes, Loops: 3));
        var random = g.Randomize(new Random(42));
        Assert.Equal(g.Stops[0], random.Stops[0]);
        Assert.NotEqual(g.Stops[1], random.Stops[1]);
        await GradientFile.SaveAsync(path, random);
        Assert.True(random.HasSameValues(await GradientFile.LoadAsync(path)));
        Assert.Equal(16, random.Stops.Count);
        Assert.Throws<ArgumentException>(() => random.AddStop());
        Assert.True(random.HasSameValues(random.Reverse().Reverse()));
        Assert.False(GradientExport.Supports(random, "css"));
        Assert.Contains("conic-gradient", GradientExport.All[0].Export(g.WithShape(new(GradientKind.Conic))));
        var radial = g.WithShape(new(GradientKind.Radial, Radius: .4, Scale: 2));
        Assert.Contains("160%", GradientExport.All[0].Export(radial));
        Assert.False(GradientExport.Supports(radial.WithShape(radial.Shape with { CenterX = .2 }), "css"));
        Assert.True(GradientPresets.All.Count >= 30);
        Assert.Equal(10, GradientPresets.All.Select(p => p.Category).Distinct().Count());
    }

    internal static MemoryStream TestPhoto(int width, int height, bool mono = false)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Blue);
        using var paint = new SKPaint { Color = SKColors.Red };
        if (!mono) canvas.DrawRect(0, 0, width * .75f, height, paint);
        var stream = new MemoryStream();
        Assert.True(bitmap.Encode(stream, SKEncodedImageFormat.Png, 100));
        stream.Position = 0;
        return stream;
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(8, 4, false)]
    [InlineData(4000, 2500, false)]
    [InlineData(1440, 2650, true)]
    public void LocalSamplingPreservesProportions(int width, int height, bool mono)
    {
        using var stream = TestPhoto(width, height, mono);
        var photo = Photo.Decode(stream, default);
        Assert.InRange(Math.Max(photo.Width, photo.Height), 1, 1440);
        var colors = PhotoPalette.Extract(photo.Samples(), 10);
        Assert.Equal(mono ? 1 : 2, colors.Length);
        Assert.Equal(mono ? 1 : .75, colors[0].Share, 2);
        Assert.Equal(photo.At(.1, .3), colors[0].Color);
        Assert.Equal("#0000FF", photo.At(1, 1).Hex);
        Assert.Equal(1, colors.Sum(p => p.Share), 6);
        if (!mono) Assert.Equal("#0000FF", PhotoPalette.Sort(colors, PaletteOrder.Brightness)[0].Color.Hex);
        Assert.Throws<InvalidDataException>(() => PhotoPalette.Extract([default], 3));
    }

    [Theory]
    [InlineData(MediaFormat.Png)]
    [InlineData(MediaFormat.Jpeg)]
    [InlineData(MediaFormat.Webp)]
    [InlineData(MediaFormat.Gif)]
    public async Task SavedFramesCanBeDecoded(MediaFormat format)
    {
        var path = Path.Combine(_folder, $"test.{format}");
        var g = Iris.WithShape(new(GradientKind.Spiral)).WithMotion(new(MotionKind.Hue, Duration: 1));
        await GradientImage.SaveAsync(path, g, new(format, 320, 180, Fps: 8, Seconds: 1), null, default);
        using var codec = SKCodec.Create(path);
        Assert.Equal(320, codec.Info.Width);
        Assert.Equal(180, codec.Info.Height);
        if (format == MediaFormat.Gif)
        {
            Assert.Equal(8, codec.FrameCount);
            Assert.Equal(1000, codec.FrameInfo.Sum(f => f.Duration));
            using var image = new SKBitmap(codec.Info.WithColorType(SKColorType.Bgra8888));
            var frames = new List<SKColor>();
            for (int i = 0; i < codec.FrameCount; i++)
            {
                Assert.Equal(SKCodecResult.Success, codec.GetPixels(image.Info, image.GetPixels(), new SKCodecOptions(i)));
                frames.Add(image.GetPixel(16, 14));
            }
            Assert.True(frames.Distinct().Count() > 3);
        }
        else
        {
            using var bitmap = SKBitmap.Decode(codec);
            Assert.NotEqual(bitmap.GetPixel(0, 0), bitmap.GetPixel(154, 120));
        }
    }

    [Fact]
    public async Task LocalMovieContainsDecodableVideoWhenFfmpegIsInstalled()
    {
        if (GradientImage.FindEncoder() is not { } ffmpeg) return;
        var path = Path.Combine(_folder, "цвет.mp4");
        await GradientImage.SaveAsync(path, Iris, new(MediaFormat.Mp4, 160, 100, Fps: 10, Seconds: 1), null, default);
        var start = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            ArgumentList = { "-v", "error", "-i", path, "-f", "framemd5", "-" }
        };
        using var child = Process.Start(start)!;
        string output = await child.StandardOutput.ReadToEndAsync();
        await child.WaitForExitAsync();
        Assert.Equal(0, child.ExitCode);
        var frames = output.Split('\n').Where(line => line.StartsWith("0,")).ToArray();
        Assert.Equal(10, frames.Length);
        Assert.Equal(10, frames.Select(l => l.Split(',')[^1]).Distinct().Count());
    }

    private sealed class CancelOnProgress(CancellationTokenSource source) : IProgress<double>
    {
        public void Report(double value) => source.Cancel();
    }

    [Fact]
    public async Task CancelledExportLeavesPreviousFileIntact()
    {
        using var source = new CancellationTokenSource();
        var path = Path.Combine(_folder, "result.gif");
        await File.WriteAllTextAsync(path, "original");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GradientImage.SaveAsync(path, Iris,
            new(MediaFormat.Gif, 150, 90), new CancelOnProgress(source), source.Token));
        Assert.Equal("original", await File.ReadAllTextAsync(path));
        Assert.Single(Directory.GetFiles(_folder));
        Assert.Throws<ArgumentException>(() => new ExportOptions(MediaFormat.Mp4, 241, 90).Validate());
    }
}
