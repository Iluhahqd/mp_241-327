using System.Numerics;

namespace Spektr.Core;

// Сетка строится один раз на кадр. После перемещения узла триангуляция
// Делоне перестраивается, поэтому рёбра не пересекаются.
internal sealed class NodeField
{
    private readonly List<Vector2> _points;
    private readonly List<Vector4> _colors;
    private readonly Triangle[] _triangles = [];
    private readonly float _power;
    private readonly float _spread;

    private readonly record struct Triangle(int A, int B, int C, Vector2 Origin, Vector2 U, Vector2 V);

    public NodeField(Vector2[] nodes, RgbColor[] colors, Shape shape)
    {
        _points = nodes.ToList();
        _colors = colors.Select(c => new Vector4(c.Rgb() * (c.Alpha / 255f), c.Alpha)).ToList();
        _power = (float)shape.Blending;
        _spread = 3 + 70 * (1 - _power) * (1 - _power);
        if (shape.Kind == GradientKind.Multiple) return;
        // Добавляем цвета по углам, чтобы сетка покрывала весь холст.
        var corners = new[] { Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY };
        var fills = corners.Select(Mix).ToArray();
        for (int i = 0; i < corners.Length; i++)
        {
            if (_points.Contains(corners[i])) continue;
            _points.Add(corners[i]);
            _colors.Add(fills[i]);
        }
        _triangles = Triangulate();
    }

    private Triangle[] Triangulate()
    {
        int count = _points.Count;
        _points.AddRange([new(-10, -10), new(12, -10), new(.5f, 12)]);
        List<(int A, int B, int C)> faces = [(count, count + 1, count + 2)];
        for (int i = 0; i < count; i++)
        {
            var edges = new HashSet<(int, int)>();
            void Edge(int a, int b)
            {
                if (!edges.Remove((b, a))) edges.Add((a, b));
            }
            for (int j = faces.Count - 1; j >= 0; j--)
            {
                var (a, b, c) = faces[j];
                Vector2 p = _points[a] - _points[i], q = _points[b] - _points[i], r = _points[c] - _points[i];
                double determinant = p.LengthSquared() * Cross(q, r) - q.LengthSquared() * Cross(p, r)
                    + r.LengthSquared() * Cross(p, q);
                if (determinant <= 0) continue;
                faces.RemoveAt(j);
                Edge(a, b); Edge(b, c); Edge(c, a);
            }
            foreach (var (a, b) in edges)
                if (Cross(_points[b] - _points[a], _points[i] - _points[a]) > 1e-9)
                    faces.Add((a, b, i));
        }
        _points.RemoveRange(count, 3);
        return faces.Where(f => f.A < count && f.B < count && f.C < count).Select(f =>
        {
            var origin = _points[f.A];
            var u = _points[f.B] - origin;
            var v = _points[f.C] - origin;
            float area = (float)Cross(u, v);
            return new Triangle(f.A, f.B, f.C, origin, new Vector2(v.Y, -v.X) / area, new Vector2(-u.Y, u.X) / area);
        }).ToArray();
    }

    private static double Cross(Vector2 a, Vector2 b) => (double)a.X * b.Y - (double)b.X * a.Y;

    // Во втором режиме каждый центр действует на весь холст с гауссовым весом.
    private Vector4 Mix(Vector2 point)
    {
        Vector4 color = default;
        float total = 0;
        for (int i = 0; i < _points.Count; i++)
        {
            float w = MathF.Exp(-_spread * Vector2.DistanceSquared(_points[i], point));
            color += w * _colors[i];
            total += w;
        }
        if (total >= 1e-20f) return color / total;

        // Если все узлы в дальнем углу, exp может округлиться до нуля.
        // Общий множитель сокращается в дроби. Ближайшему узлу даём вес 1.
        float nearest = float.PositiveInfinity;
        foreach (var p in _points) nearest = Math.Min(nearest, Vector2.DistanceSquared(p, point));
        color = default;
        total = 0;
        for (int i = 0; i < _points.Count; i++)
        {
            float w = MathF.Exp(-_spread * (Vector2.DistanceSquared(_points[i], point) - nearest));
            color += w * _colors[i];
            total += w;
        }
        return color / total;
    }

    public int At(Vector2 point)
    {
        point = Vector2.Clamp(point, Vector2.Zero, Vector2.One);
        foreach (var t in _triangles)
        {
            var d = point - t.Origin;
            float b = Vector2.Dot(t.U, d), c = Vector2.Dot(t.V, d), a = 1 - b - c;
            if (Math.Min(a, Math.Min(b, c)) < -.00001f) continue;
            float Weight(float x) => x + _power * x * (x * (3 - 2 * x) - 1);
            a = Weight(a); b = Weight(b); c = Weight(c);
            return Pack((_colors[t.A] * a + _colors[t.B] * b + _colors[t.C] * c) / (a + b + c));
        }
        return Pack(Mix(point));
    }

    private static int Pack(Vector4 c)
    {
        if (c.W < .5f) return 0;
        return ColorSpace.FromRgb(new Vector3(c.X, c.Y, c.Z) * (255 / c.W), (byte)Math.Clamp(c.W + .5f, 0, 255)).Argb;
    }
}
