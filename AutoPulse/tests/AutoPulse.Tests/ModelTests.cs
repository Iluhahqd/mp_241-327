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
            Assert.All(model.Centers.Keys, key => Assert.Equal(key, Parts.Get(key).Key));
            var optional = new[] { "plateF", "plateB", "quarterL", "quarterR", "wipers", "engine", "frunk", "serviceBay" };
            Assert.Empty(Parts.All.Select(p => p.Key).Except(optional).Except(model.Centers.Keys));
            var compartment = style switch
            {
                BodyStyle.Crossover => "engine", BodyStyle.Sedan => "frunk", _ => "serviceBay"
            };
            Assert.Contains(compartment, model.Centers.Keys);
            Assert.Equal(style switch
            {
                BodyStyle.Crossover => 57, BodyStyle.Sedan => 59, _ => 58
            }, model.Centers.Count);
            Assert.All(model.Meshes.Where(m => m.Map != null), m => Assert.Equal(m.Positions.Length, m.UV!.Length));
            Assert.Contains(model.Meshes, m => m.Map != null);
            Assert.All(model.Meshes, m => Assert.True(m.Positions.Length == m.Normals.Length && m.Indices.Max() < m.Positions.Length));
            var views = new[] { View.Home, View.Home with { Yaw = 0 }, View.Home with { Yaw = 2.3f },
                View.Home with { Pitch = 1.57f, Yaw = 0 }, model.Driver };
            var hits = new HashSet<string>();
            var timer = Stopwatch.StartNew();
            for (int i = 0; i < views.Length; i++)
            {
                renderer.Draw(model, views[i], new Vector3(86, 149, 205), new Vector3(186, 196, 209), [], [], null, null, false, true);
                for (int y = 0; y < renderer.Height; y += 3)
                for (int x = 0; x < renderer.Width; x += 3)
                    if (renderer.Hit(x, y) is { } hit) hits.Add(hit);
                SaveFrame(renderer, style + "-" + i);
            }

            // Осматриваем оба борта, двигатель с открытым капотом и задний ряд изнутри.
            foreach (var view in new[] { View.Home with { Yaw = -.93f }, View.Home with { Yaw = -2.41f },
                         View.Home with { Yaw = 3.14f }, View.Home with { Pitch = .97f },
                         views[4] with { Yaw = 1.57f }, views[4] with { Yaw = 3.11f }, views[4] with { Yaw = 0 } })
            {
                renderer.Draw(model, view, new Vector3(100), new Vector3(120), new() { ["hood"] = 1 }, [], null, null, false, false);
                for (int y = 0; y < renderer.Height; y += 2)
                for (int x = 0; x < renderer.Width; x += 2)
                    if (renderer.Hit(x, y) is { } hit) hits.Add(hit);
            }
            renderer.Draw(model, new View(-1.57f, .42f, 1, new(-1, .82f, 0)), new(100), new(130),
                new() { ["trunk"] = 1 }, [], null, null, false, false);
            for (int y = 0; y < renderer.Height; y += 2)
            for (int x = 0; x < renderer.Width; x += 2)
                if (renderer.Hit(x, y) is { } hit) hits.Add(hit);
            Assert.Empty(model.Centers.Keys.Except(hits));
            Assert.Equal("Передняя левая дверь", Parts.Get("doorFL").Name);
            Assert.True(model.Centers["wheelFL"].X > 0 && model.Centers["wheelFL"].Z < 0);
            Assert.True(model.Centers["wheelBR"].X < 0 && model.Centers["wheelBR"].Z > 0);
            Assert.True(model.Centers["trunk"].X < model.Centers["hood"].X);
            var opened = new Dictionary<string, float> { ["doorFL"] = 1, ["hood"] = 1, ["trunk"] = 1 };
            renderer.Draw(model, View.WithOpenPanels(.72f), new Vector3(210, 60, 40), new Vector3(85), opened, [], null, null, false, true);
            SaveFrame(renderer, style + "-open");
            Assert.DoesNotContain(Enumerable.Range(0, renderer.Width), x => renderer.Hit(x, 0) != null);
            renderer.Draw(model, View.WithOpenPanels(-1.05f), new Vector3(120, 155, 187), new Vector3(125), opened, [], null, null, false, true);
            SaveFrame(renderer, style + "-rear");
            if (Environment.GetEnvironmentVariable("AUTOPULSE_SCREENSHOTS") is { } dir)
            {
                timer.Restart();
                for (int j = 0; j < 45; j++)
                    renderer.Draw(model, View.Home with { Yaw = j * .14f }, new Vector3(80), new Vector3(145), [], [], null, null, false, false);
                File.WriteAllText(Path.Combine(dir, style + ".txt"), $"{timer.Elapsed.TotalMilliseconds / 45:F2} ms/frame");
            }
        }
    }

    [AvaloniaFact]
    public void BumperOutlineLeavesOtherPartsAndReflectionUntouched()
    {
        var renderer = new StudioRenderer(940, 430);
        foreach (var style in Enum.GetValues<BodyStyle>())
        {
            var model = CarModel.Load(style);
            var angle = new View(1.22f, .13f, 1.22f, new(.43f, .79f, 0));
            void Draw(string? hover) => renderer.Draw(model, angle, new(67, 103, 158), new(190), [], [], null, hover, false, true);
            Draw(null);
            var original = renderer.Pixels.ToArray();
            Draw("nose");
            SaveFrame(renderer, style + "-hover");
            int changed = 0, stroke = 0;
            HashSet<string?> visible = [];
            for (var i = 0; i < original.Length; i++)
            {
                var hit = renderer.Hit(i % renderer.Width, i / renderer.Width);
                visible.Add(hit);
                if (original[i] == renderer.Pixels[i]) continue;
                Assert.Equal("nose", hit);
                changed++;
                if ((renderer.Pixels[i] & 255) >= 240 && (renderer.Pixels[i] >> 8 & 255) >= 210) stroke++;
            }
            Assert.True(changed > 1000 && stroke > 250 && stroke < changed / 2);
            foreach (var key in new[] { "grille", "lightL", "fogL", "hood", "badge" }) Assert.Contains(key, visible);
        }
    }

    [AvaloniaFact]
    public void DoorsCarryTheirWindowsHandlesAndInteriorPanels()
    {
        foreach (var style in Enum.GetValues<BodyStyle>())
        {
            var model = CarModel.Load(style);
            foreach (var side in new[] { "L", "R" })
            foreach (var row in new[] { "F", "B" })
            {
                string suffix = row + side, door = "door" + suffix;
                var pieces = model.Meshes.Where(m => m.Parent == door).Select(m => m.Key).ToArray();
                Assert.Contains("glass" + suffix, pieces);
                Assert.Contains("trim" + side, pieces);
                Assert.Contains("handle" + suffix, pieces);
                if (row == "F") Assert.Contains("mirror" + side, pieces);
                var center = model.Centers[door];
                var moved = Vector3.Transform(center, model.Hinge(door, 1));
                Assert.True(Math.Abs(moved.Z) > Math.Abs(center.Z) + .2f);
            }
            foreach (var panel in new[] { "trunk", "hood" })
            {
                var center = model.Centers[panel];
                Assert.True(Vector3.Transform(center, model.Hinge(panel, 1)).Y > center.Y + .12f);
            }
        }
    }

    [AvaloniaFact]
    public void InterchangeableRimsFitTheOriginalWheels()
    {
        var renderer = new StudioRenderer(720, 340);
        foreach (var body in Enum.GetValues<BodyStyle>())
        foreach (var design in new[] { RimDesign.MultiSpoke, RimDesign.FiveSpoke })
        {
            var model = CarModel.Load(body, design);
            var stock = CarModel.Load(body);
            foreach (var key in new[] { "rimFL", "rimFR", "rimBL", "rimBR" })
            {
                var rim = Assert.Single(model.Meshes, m => m.Key == key && m.Material == "rim");
                var center = (rim.Positions.Aggregate(Vector3.Min) + rim.Positions.Aggregate(Vector3.Max)) / 2;
                Assert.InRange(Math.Abs(center.X - stock.Centers[key].X), 0, .025f);
                Assert.InRange(Math.Abs(center.Y - stock.Centers[key].Y), 0, .025f);
                Assert.All(rim.Normals, n => Assert.True(float.IsFinite(n.X + n.Y + n.Z)));
            }
            renderer.Draw(model, View.Home with { Yaw = .3f }, new(66, 113, 158), new(196, 159, 98),
                [], [], null, null, false, true);
            SaveFrame(renderer, $"{body}-{design}");
            Assert.Contains(Enumerable.Range(0, renderer.Pixels.Length),
                i => renderer.Hit(i % renderer.Width, i / renderer.Width) == "rimFL");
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
