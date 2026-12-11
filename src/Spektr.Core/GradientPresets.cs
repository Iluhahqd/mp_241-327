using System.Collections.ObjectModel;

namespace Spektr.Core;

public sealed record GradientPreset(string Id, string Name, Gradient Gradient);

public static class GradientPresets
{
    public static ReadOnlyCollection<GradientPreset> All { get; } = Array.AsReadOnly<GradientPreset>(
    [
        Make("iris", "Ирис", 138, ("#4239D2", 0), ("#A345DB", 52), ("#FFA171", 100)),
        Make("dawn", "Рассвет", 120, ("#6A35B9", 0), ("#FF6F7D", 57), ("#FFBC70", 100)),
        Make("lagoon", "Лагуна", 140, ("#0C447B", 0), ("#087F8C", 49), ("#76E2B3", 100)),
        Make("mint", "Мята", 126, ("#156A62", 0), ("#88D8A4", 63), ("#E4F4B0", 100)),
        Make("peach", "Персик", 135, ("#F581A8", 0), ("#FFCEA1", 100)),
        Make("midnight", "Полночь", 160, ("#161431", 0), ("#334483", 58), ("#8075DE", 100))
    ]);

    public static Gradient Default => All[0].Gradient;

    public static GradientPreset? Find(string id) =>
        All.FirstOrDefault(preset => string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase));

    private static GradientPreset Make(string id, string name, int angle, params (string Hex, int Position)[] stops) =>
        new(id, name, new Gradient(angle, stops.Select(stop => new ColorStop(RgbColor.Parse(stop.Hex), stop.Position))));
}
