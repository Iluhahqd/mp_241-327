using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using AutoPulse.Core;
using AutoPulse.Desktop.Studio;
using Avalonia.Headless.XUnit;
using SkiaSharp;
using Xunit;

namespace AutoPulse.Tests;

public sealed class ModelTests
{
    [AvaloniaFact]
    public void AllBodiesHavePickablePartsAndMovingPanels()
    {
        var renderer = new StudioRenderer(940, 430);
        foreach (var style in Enum.GetValues<BodyStyle>())
        {
            var model = CarModel.Load(style);
            Assert.Equal(Parts.All.Select(p => p.Key).Order(), model.Centers.Keys.Order());
            Assert.All(model.Meshes, m => Assert.True(m.Positions.Length <= 8192 && m.Indices.Max() < m.Positions.Length));
            var views = new[] { View.Home, View.Home with { Yaw = 0 }, View.Home with { Yaw = 2.3f },
                View.Home with { Pitch = 1.57f, Yaw = 0 }, new View(-1.57f, .31f, 1, new(-.12f, 1.18f, -.315f), true) };
            var hits = new HashSet<string>();
            var timer = Stopwatch.StartNew();
            for (int i = 0; i < views.Length; i++)
            {
                renderer.Draw(model, views[i], new Vector3(86,149,205), new Vector3(186,196,209), [], [], null, null, false, true);
                for (int y = 0; y < renderer.Height; y += 3)
                for (int x = 0; x < renderer.Width; x += 3)
                    if (renderer.Hit(x,y) is { } hit) hits.Add(hit);
                SaveFrame(renderer, style + "-" + i);
            }

            Assert.Contains("doorFL", hits);
            Assert.Contains("hood", hits);
            Assert.Contains("wheelBL", hits);
            Assert.Contains("trunk", hits);
            Assert.Contains("steering", hits);
            var opened = new Dictionary<string, float> { ["doorFL"] = 1, ["hood"] = 1, ["trunk"] = 1 };
            renderer.Draw(model, View.Home, new Vector3(210,60,40), new Vector3(85), opened, [], null, null, false, true);
            SaveFrame(renderer, style + "-open");
            if (Environment.GetEnvironmentVariable("AUTOPULSE_SCREENSHOTS") is { } dir)
            {
                timer.Restart();
                for (int j = 0; j < 45; j++)
                    renderer.Draw(model, View.Home with { Yaw = j * .14f }, new Vector3(80), new Vector3(145), [], [], null, null, false, false);
                File.WriteAllText(Path.Combine(dir, style + ".txt"), $"{timer.Elapsed.TotalMilliseconds / 45:F2} ms/frame");
            }
        }
    }

    private static void SaveFrame(StudioRenderer renderer, string name)
    {
        if (Environment.GetEnvironmentVariable("AUTOPULSE_SCREENSHOTS") is not { } dir) return;
        using var bitmap = new SKBitmap(renderer.Width, renderer.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        Marshal.Copy(renderer.Pixels, 0, bitmap.GetPixels(), renderer.Pixels.Length);
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        bitmap.Encode(file, SKEncodedImageFormat.Png, 95);
    }
}
