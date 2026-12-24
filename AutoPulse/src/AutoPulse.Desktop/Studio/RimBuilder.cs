using System.Numerics;
using AutoPulse.Core;

namespace AutoPulse.Desktop.Studio;

internal static class RimBuilder
{
    // Радиус обода и вылет берём из штатной сетки. Шина остаётся на месте.
    public static IEnumerable<Mesh> Replace(IGrouping<string, Mesh> original, RimDesign design)
    {
        var points = original.Where(m => m.Material == "rim").SelectMany(m => m.Positions).ToArray();
        var lo = points.Aggregate(Vector3.Min);
        var hi = points.Aggregate(Vector3.Max);
        int side = original.Key.EndsWith('L') ? -1 : 1;
        float radius = (hi.Y - lo.Y) * .5f;
        var center = (lo + hi) * .5f;
        center.Z = (side < 0 ? lo.Z : hi.Z) + side * .001f;
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var indices = new List<int>();

        Vector3 Point(float angle, float r, float depth) =>
            center + radius * new Vector3(r * MathF.Cos(angle), r * MathF.Sin(angle), side * depth);

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first = positions.Count;
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            positions.AddRange([a, b, c, d]);
            normals.AddRange([normal, normal, normal, normal]);
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }

        void Ring(float inner, float outer, float start, float end, int steps = 64)
        {
            for (int i = 0; i < steps; i++)
            {
                float a = i * MathF.Tau / steps, b = (i + 1) * MathF.Tau / steps;
                Face(Point(a, inner, start), Point(a, outer, end), Point(b, outer, end), Point(b, inner, start));
            }
        }

        Mesh Finish(string material, Vector3 color)
        {
            var result = new Mesh(original.Key, original.Key, material, color, positions.ToArray(), normals.ToArray(),
                indices.ToArray(), null, null);
            positions.Clear();
            normals.Clear();
            indices.Clear();
            return result;
        }

        Ring(0, .96f, -.34f, -.34f);
        Ring(.92f, .92f, -.34f, -.045f);
        Ring(.98f, .98f, -.82f, -.01f);
        yield return Finish("dark", new(24, 27, 33));

        Ring(.24f, .77f, -.24f, -.24f);
        Ring(.93f, .99f, -.012f, -.008f);
        Ring(0, .108f, 0, -.01f);
        yield return Finish("chrome", new(136, 148, 163));

        Ring(.88f, .95f, -.052f, -.008f);
        Ring(.1f, .25f, -.016f, -.05f, 32);
        int count = design == RimDesign.FiveSpoke ? 5 : 12;
        for (int i = 0; i < count; i++)
        {
            float a = MathF.Tau * i / count, b = a + (count == 5 ? .09f : .19f);
            float width = 1.8f / count;
            var p = Point(a - width, .21f, -.042f);
            var q = Point(a + width, .21f, -.042f);
            var r = Point(b + width * .25f, .94f, -.021f);
            var s = Point(b - width * .25f, .94f, -.021f);
            var offset = Vector3.UnitZ * (side * .025f);
            var ridge = (p + q) / 2 + offset;
            var tip = (r + s) / 2 + offset;
            Face(p, ridge, tip, s);
            Face(ridge, q, r, tip);
            Face(p, s, s - 4 * offset, p - 4 * offset);
            Face(q, r, r - 4 * offset, q - 4 * offset);
        }
        yield return Finish("rim", new(180));
    }
}
