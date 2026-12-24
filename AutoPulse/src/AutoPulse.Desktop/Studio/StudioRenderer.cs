using System.Numerics;
using AutoPulse.Core;

namespace AutoPulse.Desktop.Studio;

internal readonly record struct View(float Yaw, float Pitch, float Zoom, Vector3 Target, bool Inside = false)
{
    public static View Home => new(.71f, .203f, 1.10f, new(.09f, .55f, 0));
    public static View WithOpenPanels(float yaw) => new(yaw, .235f, .78f, new(0, 1.06f, 0));
    public Vector3 Axis => new(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), -MathF.Cos(Yaw) * MathF.Cos(Pitch));
    public Vector3 Right => new(-MathF.Cos(Yaw), 0, -MathF.Sin(Yaw));
    public Vector3 Up => Vector3.Cross(Axis, Right);
}

// Растеризация в обычный буфер памяти работает и без WebView, драйвера OpenGL и сети.
internal sealed class StudioRenderer(int width, int height)
{
    public readonly int Width = width, Height = height;
    public readonly int[] Pixels = new int[width * height];
    private readonly float[] _depth = new float[width * height];
    private readonly int[] _opaque = new int[width * height];
    private readonly int[] _hits = new int[width * height];
    private Vertex[] _vertices = [];
    private readonly record struct Vertex(Vector3 Screen, Vector3 Color, Vector2 UV);
    private CarModel? _model;

    public string? Hit(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height || _hits[y * Width + x] == 0
        ? null : _model!.Meshes[_hits[y * Width + x] - 1].Key;

    public void Draw(CarModel model, View view, Vector3 paint, Vector3 rims, Dictionary<string, float> openings,
        Dictionary<string, Vector3> marks, string? active, string? hover, bool light, bool detailed)
    {
        _model = model;
        Array.Clear(_depth);
        Array.Clear(_hits);
        Array.Clear(Pixels);
        var axis = view.Axis;
        var right = view.Right;
        var up = view.Up;
        float focal = view.Inside ? Height * .69f * view.Zoom : Math.Min(Width * 1.41f, Height * 2.85f) * view.Zoom;
        var eye = view.Inside ? view.Target : view.Target + axis * 8.8f;

        Vector3 Project(Vector3 point)
        {
            var delta = point - eye;
            float inverse = 1 / Vector3.Dot(-axis, delta);
            return new Vector3(.5f * Width + Vector3.Dot(right, delta) * inverse * focal,
                .5f * Height - Vector3.Dot(up, delta) * inverse * focal, inverse);
        }

        if (!view.Inside)
        {
            var floor = Project(new Vector3(0, 0, 0));
            float rx = focal / 8.8f * (1.27f + 1.16f * MathF.Abs(MathF.Cos(view.Yaw)));
            float ry = focal / 8.8f * (.28f + MathF.Abs(axis.Y) * 1.63f);
            float tilt = MathF.Sin(view.Yaw * 2) * axis.Y * -.56f;
            for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var dx = (x - floor.X) / rx;
                var dy = (y - floor.Y - tilt * (x - floor.X)) / ry;
                var shade = Math.Clamp(1.24f - dx * dx - dy * dy, 0, 1);
                Pixels[y * Width + x] = (int)(shade * shade * (light ? 95 : 194)) << 24;
            }
        }
        var transforms = openings.ToDictionary(p => p.Key, p => model.Hinge(p.Key, p.Value));
        bool glassPass = false;
        for (int index = 0; index < model.Meshes.Length; index++)
        {
            var mesh = model.Meshes[index];
            if (!glassPass && mesh.Material == "glass")
            {
                // Один слой тонировки, даже когда стекло имеет две стороны.
                Pixels.CopyTo(_opaque, 0);
                glassPass = true;
            }
            if (_vertices.Length < mesh.Positions.Length) _vertices = new Vertex[mesh.Positions.Length];
            var move = transforms.TryGetValue(mesh.Parent, out var matrix);
            var color = mesh.Material switch { "paint" => paint, "rim" => rims, _ => mesh.Color };
            if (marks.TryGetValue(mesh.Key, out var mark))
                color = Vector3.Lerp(color, mark, .77f);

            for (int i = 0; i < mesh.Positions.Length; i++)
            {
                var position = mesh.Positions[i];
                var normal = mesh.Normals[i];
                if (move)
                {
                    position = Vector3.Transform(position, matrix);
                    normal = Vector3.TransformNormal(normal, matrix);
                }
                var screen = Project(position);
                var lighting = Shade(mesh.Material, color, normal, position, Vector3.Normalize(eye - position), light);
                _vertices[i] = new Vertex(screen, lighting, mesh.UV is null ? default : mesh.UV[i] * screen.Z);
            }

            var ids = mesh.Indices;
            for (int i = 0; i < ids.Length; i += 3)
                Triangle(_vertices[ids[i]], _vertices[ids[i + 1]], _vertices[ids[i + 2]], index + 1, mesh.Map, mesh.Material == "glass" ? (view.Inside ? .18f : .67f) : 1);
        }

        if (detailed && !view.Inside && view.Pitch is > .02f and < .56f)
            FloorReflection();
        if (active != null || hover != null) Outline(model, active, hover);
    }

    // Сравниваем ключи видимых деталей. Швы между материалами одной панели
    // не дают лишних линий, а соседние детали и отражение остаются нетронутыми.
    private void Outline(CarModel model, string? active, string? hover)
    {
        Span<byte> state = stackalloc byte[model.Meshes.Length + 1];
        state[0] = 0;
        for (int i = 0; i < model.Meshes.Length; i++)
        {
            var key = model.Meshes[i].Key;
            state[i + 1] = key == hover ? (byte)2 : key == active ? (byte)1 : (byte)0;
        }

        int stroke = Math.Clamp((int)MathF.Round(Height / 220f), 2, 5);
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int at = y * Width + x;
            byte kind = state[_hits[at]];
            if (kind == 0) continue;
            int distance = 1;
            for (; distance <= stroke * 2; distance++)
            {
                int step = distance * Width;
                if ((x >= distance && state[_hits[at - distance]] != kind) ||
                    (x + distance < Width && state[_hits[at + distance]] != kind) ||
                    (y >= distance && state[_hits[at - step]] != kind) ||
                    (y + distance < Height && state[_hits[at + step]] != kind)) break;
            }

            int rgb = Pixels[at];
            var baseColor = new Vector3(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
            var accent = kind == 2 ? new Vector3(71, 238, 255) : new Vector3(62, 182, 255);
            float weight = distance <= stroke ? .96f : distance <= 2 * stroke
                ? .55f - .28f * (distance - stroke) / stroke : kind == 2 ? .08f : .23f;
            var result = Vector3.Lerp(baseColor, distance == 1 ? new Vector3(205, 255, 255) : accent, weight);
            Pixels[at] = unchecked((int)0xff000000) | (int)result.X << 16 | (int)result.Y << 8 | (int)result.Z;
        }
    }

    private void FloorReflection()
    {
        for (int x = 0; x < Width; x++)
        {
            int bottom = Height - 1;
            while (bottom > 0 && _hits[bottom * Width + x] == 0) bottom--;
            for (int i = 1; i < Height * .19f && bottom + i < Height && bottom >= i; i++)
            {
                int source = (bottom - i) * Width + x;
                if (_hits[source] == 0) continue;
                int target = (bottom + i) * Width + x;
                var scale = .098f * MathF.Pow(1 - i / (Height * .19f), 2);
                int c = Pixels[source];
                Pixels[target] = Math.Max(Pixels[target] >>> 24, (int)(scale * 255)) << 24
                    | (int)((c >> 16 & 255) * scale) << 16 | (int)((c >> 8 & 255) * scale) << 8 | (int)((c & 255) * scale);
            }
        }
    }

    private static Vector3 Shade(string material, Vector3 color, Vector3 n, Vector3 point, Vector3 view, bool light)
    {
        if (material is "led" or "ice" or "amber" or "display") return color;
        if (Vector3.Dot(n, view) < 0) n = -n;
        float diffuse = Math.Clamp(.53f + .45f * n.Y + .19f * n.X - .12f * n.Z, .26f, 1.15f);
        if (material.StartsWith("fabric", StringComparison.Ordinal) || material is "cloth" or "white" or "wood")
            return color * (.42f + .74f * diffuse);
        if (material == "tire") return color * (.5f + diffuse);
        if (material is "black" or "dark" or "seat" or "trim") return color * (diffuse + .27f);

        // Длинные софтбоксы отражаются в лаке по мере поворота поверхности к камере.
        var ray = Vector3.Reflect(-view, n);
        float horizon = ray.Y + point.Y * .12f;
        float fresnel = 1 - Math.Clamp(Vector3.Dot(n, view), 0, 1);
        float band = Math.Clamp(1 - MathF.Abs(horizon - .45f + .12f * ray.X) * 8, 0, 1);
        float top = Math.Clamp(1 - MathF.Abs(horizon - 1 + .28f * ray.Z) * 6, 0, 1);
        float edge = Math.Clamp(1 - MathF.Abs(ray.X + .58f + .08f * point.Z) * 12, 0, 1);
        float spec = 64 * band + 58 * top + 37 * edge + 57 * fresnel * fresnel;
        if (material == "glass")
        {
            float streak = Math.Clamp(1 - MathF.Abs(.8f * ray.X + .24f * point.X - .2f) * 3.1f, 0, 1);
            spec = spec * .45f + streak * 29 + 6 + (light ? 12 : 0);
        }
        if (material == "paint")
        {
            float floor = Math.Clamp(1 - MathF.Abs(horizon + .02f) * 4.8f, 0, 1);
            diffuse *= 1.02f - .44f * floor;
        }
        if (material is "rim" or "chrome") diffuse = diffuse * .95f + ray.Y * .28f;
        if (material == "red") return color * (.69f + .55f * diffuse) + new Vector3(spec * .25f);
        return color * diffuse + new Vector3(.84f, .93f, 1) * spec;
    }

    // Одновременно с глубиной записываем номер видимого треугольника по его сетке.
    // При выборе мышью потребуется ровно одно чтение, даже если панели перекрываются.
    private void Triangle(in Vertex a, in Vertex b, in Vertex c, int id, Texture? map, float opacity)
    {
        var p = a.Screen;
        var q = b.Screen;
        var r = c.Screen;
        if (p.Z <= 0 || q.Z <= 0 || r.Z <= 0 || Math.Max(p.Z, Math.Max(q.Z, r.Z)) > 32) return;
        var low = Vector3.Min(p, Vector3.Min(q, r));
        var high = Vector3.Max(p, Vector3.Max(q, r));
        int left = Math.Max((int)MathF.Ceiling(low.X), 0), right = Math.Min((int)high.X, Width - 1);
        int top = Math.Max((int)MathF.Ceiling(low.Y), 0), bottom = Math.Min((int)high.Y, Height - 1);
        if (left > right || top > bottom) return;
        var u = q - p;
        var v = r - p;
        float det = u.X * v.Y - u.Y * v.X;
        if (Math.Abs(det) < .00001f) return;
        for (int y = top; y <= bottom; y++)
        {
            float m = ((left - p.X) * v.Y - (y - p.Y) * v.X) / det;
            float n = ((y - p.Y) * u.X - (left - p.X) * u.Y) / det;
            for (int x = left; x <= right; x++, m += v.Y / det, n -= u.Y / det)
            {
                if (m < -.00001f || n < -.00001f || m + n > 1.00001f) continue;
                int at = y * Width + x;
                float depth = p.Z + m * u.Z + n * v.Z;
                if (depth <= _depth[at]) continue;
                _depth[at] = depth;
                _hits[at] = id;
                var rgb = Vector3.Clamp(a.Color + m * (b.Color - a.Color) + n * (c.Color - a.Color), Vector3.Zero, new Vector3(255));
                if (map is not null)
                {
                    var uv = (a.UV + m * (b.UV - a.UV) + n * (c.UV - a.UV)) / depth;
                    rgb *= map.Sample(uv);
                }
                if (opacity < 1)
                {
                    int behind = _opaque[at];
                    var background = (behind >>> 24) < 255
                        ? (opacity < .5f ? new Vector3(142, 166, 186) : new Vector3(39, 49, 66))
                        : new Vector3(behind >> 16 & 255, behind >> 8 & 255, behind & 255);
                    rgb = Vector3.Lerp(background, rgb, opacity);
                }
                Pixels[at] = unchecked((int)0xff000000) | (int)rgb.X << 16 | (int)rgb.Y << 8 | (int)rgb.Z;
            }
        }
    }
}
