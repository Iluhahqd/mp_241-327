using System.Globalization;

namespace Spektr.Core;

public interface IGradientExporter
{
    string Id { get; }
    string Name { get; }
    string Extension { get; }
    string Export(Gradient gradient);
}

public static class GradientExport
{
    public static IReadOnlyList<IGradientExporter> All { get; } =
        Array.AsReadOnly<IGradientExporter>([new CssExporter(), new SwiftUiExporter(), new ComposeExporter()]);

    public static IGradientExporter? Find(string id) =>
        All.FirstOrDefault(exporter => string.Equals(exporter.Id, id, StringComparison.OrdinalIgnoreCase));

    public static bool Supports(Gradient gradient, string id)
    {
        var s = gradient.Shape;
        if (s.Inverse || s.Repeat != 1) return false;
        if (s.Kind == GradientKind.Linear)
            return s.Scale == 1 && s.CenterX == .5 && s.CenterY == .5;
        return id == "css" && (s.Kind == GradientKind.Conic ||
            s.Kind == GradientKind.Radial && s.CenterX == .5 && s.CenterY == .5);
    }

    private static void Require(Gradient gradient, string id)
    {
        if (!Supports(gradient, id))
            throw new ArgumentException("Для этой геометрии выберите экспорт изображения.");
    }

    private static string Number(double value) =>
        (value == 0 ? 0 : value).ToString("0.########", CultureInfo.InvariantCulture);

    private sealed class CssExporter : IGradientExporter
    {
        public string Id => "css";
        public string Name => "CSS";
        public string Extension => "css";

        public string Export(Gradient gradient)
        {
            Require(gradient, Id);
            // Для центра холста радиус closest-side равен половине короткой стороны.
            double factor = gradient.Shape.Kind == GradientKind.Radial ? 2 * gradient.Shape.Radius * gradient.Shape.Scale : 1;
            var stops = string.Join(", ", gradient.Stops.Select(stop => $"{stop.Color.Hex} {Number(stop.Position * factor)}%"));
            if (gradient.Shape.Kind == GradientKind.Radial)
                return $"background: radial-gradient(circle closest-side, {stops});";
            if (gradient.Shape.Kind == GradientKind.Conic)
                return $"background: conic-gradient(from {gradient.Angle}deg at {Number(100 * gradient.Shape.CenterX)}% {Number(100 * gradient.Shape.CenterY)}%, {stops});";
            return $"background: linear-gradient({gradient.Angle}deg, {stops});";
        }
    }

    private sealed class SwiftUiExporter : IGradientExporter
    {
        public string Id => "swiftui";
        public string Name => "SwiftUI";
        public string Extension => "swift";

        public string Export(Gradient gradient)
        {
            Require(gradient, Id);
            var (x, y) = gradient.Direction;
            var stops = string.Join(",\n", gradient.Stops.Select(stop =>
            {
                var color = stop.Color;
                return $"                    .init(color: .init(.sRGB, red: {Number(color.Red / 255d)}, green: {Number(color.Green / 255d)}, blue: {Number(color.Blue / 255d)}, opacity: {Number(color.Alpha / 255d)}), location: {Number(stop.Position / 100d)})";
            }));

            return $$"""
                import SwiftUI

                struct SpektrBackground: View {
                    var body: some View {
                        GeometryReader { geometry in
                            let width = max(geometry.size.width, 1)
                            let height = max(geometry.size.height, 1)
                            let dx: CGFloat = {{Number(x)}}
                            let dy: CGFloat = {{Number(y)}}
                            let halfSpan = (abs(dx) * width + abs(dy) * height) / 2
                            LinearGradient(
                                stops: [
                {{stops}}
                                ],
                                startPoint: UnitPoint(x: 0.5 - dx * halfSpan / width, y: 0.5 - dy * halfSpan / height),
                                endPoint: UnitPoint(x: 0.5 + dx * halfSpan / width, y: 0.5 + dy * halfSpan / height)
                            )
                        }
                    }
                }
                """;
        }
    }

    private sealed class ComposeExporter : IGradientExporter
    {
        public string Id => "compose";
        public string Name => "Jetpack Compose";
        public string Extension => "kt";

        public string Export(Gradient gradient)
        {
            Require(gradient, Id);
            var (x, y) = gradient.Direction;
            var stops = string.Join("\n", gradient.Stops.Select(stop =>
                $"            {Number(stop.Position / 100d)}f to Color(0x{stop.Color.Argb:X8}),"));

            return $$"""
                import androidx.compose.ui.Modifier
                import androidx.compose.ui.draw.drawBehind
                import androidx.compose.ui.geometry.Offset
                import androidx.compose.ui.graphics.Brush
                import androidx.compose.ui.graphics.Color
                import kotlin.math.abs

                fun Modifier.spektrBackground(): Modifier = drawBehind {
                    val dx = {{Number(x)}}f
                    val dy = {{Number(y)}}f
                    val halfSpan = (abs(dx) * size.width + abs(dy) * size.height) / 2
                    val offset = Offset(dx * halfSpan, dy * halfSpan)
                    drawRect(
                        brush = Brush.linearGradient(
                {{stops}}
                            start = center - offset,
                            end = center + offset
                        )
                    )
                }
                """;
        }
    }
}
