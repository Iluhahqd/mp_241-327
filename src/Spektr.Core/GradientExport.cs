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

    private static string Number(double value) =>
        (value == 0 ? 0 : value).ToString("0.########", CultureInfo.InvariantCulture);

    private sealed class CssExporter : IGradientExporter
    {
        public string Id => "css";
        public string Name => "CSS";
        public string Extension => "css";

        public string Export(Gradient gradient)
        {
            var stops = string.Join(", ", gradient.Stops.Select(stop => $"{stop.Color.Hex} {stop.Position}%"));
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
            var (x, y) = gradient.Direction;
            var stops = string.Join(",\n", gradient.Stops.Select(stop =>
            {
                var color = stop.Color;
                return $"                    .init(color: .init(.sRGB, red: {Number(color.Red / 255d)}, green: {Number(color.Green / 255d)}, blue: {Number(color.Blue / 255d)}, opacity: 1), location: {Number(stop.Position / 100d)})";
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
            var (x, y) = gradient.Direction;
            var stops = string.Join("\n", gradient.Stops.Select(stop =>
                $"            {Number(stop.Position / 100d)}f to Color(0xFF{stop.Color.Hex[1..]}),"));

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
