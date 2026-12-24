using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using AutoPulse.Core;
using Avalonia.Platform;
using SkiaSharp;

namespace AutoPulse.Desktop.Studio;

internal record Mesh(string Key, string Parent, string Material, Vector3 Color,
    Vector3[] Positions, Vector3[] Normals, int[] Indices, Vector2[]? UV, Texture? Map);

internal sealed class Texture
{
    private readonly int _width, _height;
    private readonly SKColor[] _pixels;

    public Vector3 Sample(Vector2 uv)
    {
        int x = (int)((uv.X - MathF.Floor(uv.X)) * _width);
        int y = (int)((uv.Y - MathF.Floor(uv.Y)) * _height);
        var c = _pixels[Math.Min(y, _height - 1) * _width + Math.Min(x, _width - 1)];
        return new(c.Red / 255f, c.Green / 255f, c.Blue / 255f);
    }

    public Texture(ReadOnlySpan<byte> data)
    {
        using var bitmap = SKBitmap.Decode(data.ToArray());
        _width = bitmap.Width;
        _height = bitmap.Height;
        _pixels = bitmap.Pixels;
    }
}

internal sealed class CarModel
{
    private static readonly Dictionary<(BodyStyle, RimDesign), CarModel> Cache = [];
    public readonly Mesh[] Meshes;
    public readonly Dictionary<string, Vector3> Centers;
    public readonly BodyStyle Style;
    public static CarModel Load(BodyStyle style, RimDesign design = RimDesign.Factory)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue((style, design), out var model)) return model;
            return Cache[(style, design)] = design == RimDesign.Factory ? new(style) : new(Load(style), design);
        }
    }

    private CarModel(CarModel stock, RimDesign design)
    {
        Style = stock.Style;
        Centers = stock.Centers;
        var groups = stock.Meshes.Where(m => m.Key.StartsWith("rim", StringComparison.Ordinal)).GroupBy(m => m.Key);
        Meshes = groups.SelectMany(g => RimBuilder.Replace(g, design))
            .Concat(stock.Meshes.Where(m => !m.Key.StartsWith("rim", StringComparison.Ordinal))).ToArray();
    }

    // Читаем только собственные GLB с плотно упакованными float3 и индексами uint32.
    private CarModel(BodyStyle style)
    {
        Style = style;
        using var stream = AssetLoader.Open(new Uri($"avares://AutoPulse.Desktop/Assets/Cars/{style}.glb"));
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x46546C67 || reader.ReadUInt32() != 2)
            throw new InvalidDataException("Неверный формат 3D-модели.");
        reader.ReadUInt32();
        int length = reader.ReadInt32();
        reader.ReadUInt32();
        using var document = JsonDocument.Parse(reader.ReadBytes(length));
        var root = document.RootElement;
        var binarySize = reader.ReadInt32();
        reader.ReadUInt32();
        var data = reader.ReadBytes(binarySize);
        T[] Read<T>(JsonElement index) where T : unmanaged
        {
            var accessor = root.GetProperty("accessors")[index.GetInt32()];
            var view = root.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
            var bytes = data.AsSpan(view.GetProperty("byteOffset").GetInt32(), view.GetProperty("byteLength").GetInt32());
            return MemoryMarshal.Cast<byte, T>(bytes).ToArray();
        }

        var textures = new List<Texture>();
        if (root.TryGetProperty("textures", out var images))
        {
            foreach (var image in images.EnumerateArray())
            {
                var source = root.GetProperty("images")[image.GetProperty("source").GetInt32()];
                var view = root.GetProperty("bufferViews")[source.GetProperty("bufferView").GetInt32()];
                textures.Add(new Texture(data.AsSpan(view.GetProperty("byteOffset").GetInt32(), view.GetProperty("byteLength").GetInt32())));
            }
        }

        var meshes = new List<Mesh>();
        foreach (var mesh in root.GetProperty("meshes").EnumerateArray())
        {
            // После @ указана петля, которую используют соседние детали двери.
            var keys = mesh.GetProperty("name").GetString()!.Split('@');
            Parts.Get(keys[0]);
            foreach (var primitive in mesh.GetProperty("primitives").EnumerateArray())
            {
                var attributes = primitive.GetProperty("attributes");
                var material = root.GetProperty("materials")[primitive.GetProperty("material").GetInt32()];
                var pbr = material.GetProperty("pbrMetallicRoughness");
                var rgb = pbr.GetProperty("baseColorFactor");
                var texture = pbr.TryGetProperty("baseColorTexture", out var map)
                    ? textures[map.GetProperty("index").GetInt32()] : null;
                meshes.Add(new Mesh(keys[0], keys[^1], material.GetProperty("name").GetString()!,
                    new Vector3(rgb[0].GetSingle(), rgb[1].GetSingle(), rgb[2].GetSingle()) * 255,
                    Read<Vector3>(attributes.GetProperty("POSITION")), Read<Vector3>(attributes.GetProperty("NORMAL")),
                    Read<int>(primitive.GetProperty("indices")),
                    texture == null ? null : Read<Vector2>(attributes.GetProperty("TEXCOORD_0")), texture));
            }
        }
        // Стёкла рисуются после всех непрозрачных поверхностей салона.
        Meshes = meshes.OrderBy(m => m.Material == "glass").ToArray();
        Centers = Meshes.GroupBy(m => m.Key).ToDictionary(g => g.Key, g =>
        {
            var points = g.SelectMany(m => m.Positions).ToArray();
            return (points.Aggregate(Vector3.Min) + points.Aggregate(Vector3.Max)) / 2;
        });
    }

    public View Driver => Style switch
    {
        BodyStyle.Crossover => new(-1.57f, .38f, 1, new(.062f, 1.366f, -.37f), true),
        BodyStyle.Hatchback => new(-1.57f, .31f, 1, new(-.14f, 1.21f, -.33f), true),
        _ => new(-1.57f, .32f, 1, new(.02f, 1.15f, -.40f), true)
    };

    public Matrix4x4 Hinge(string key, float open)
    {
        if (open == 0) return Matrix4x4.Identity;
        // Оси в метрах после приведения каждой модели к общей системе координат.
        var (front, rear, side, hood, trunk) = Style switch
        {
            BodyStyle.Crossover => (.87f, -.11f, .88f, new Vector3(1.05f, 1.18f, 0), new Vector3(-1.82f, 1.61f, 0)),
            BodyStyle.Hatchback => (.805f, -.338f, .81f, new Vector3(.82f, 1.01f, 0), new Vector3(-1.19f, 1.45f, 0)),
            _ => (1.02f, -.112f, .895f, new Vector3(1.23f, .88f, 0), new Vector3(-1.53f, 1.20f, 0))
        };
        if (key.StartsWith("door", StringComparison.Ordinal))
        {
            int sign = key.EndsWith('L') ? -1 : 1;
            return Matrix4x4.CreateRotationY(sign * open * 1.08f, new(key[4] == 'F' ? front : rear, 0, sign * side));
        }
        return key switch
        {
            "hood" => Matrix4x4.CreateRotationZ(open * .91f, hood),
            "trunk" => Matrix4x4.CreateRotationZ(-open * 1.14f, trunk),
            _ => Matrix4x4.Identity
        };
    }
}
