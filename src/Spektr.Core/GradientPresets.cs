using System.Collections.ObjectModel;

namespace Spektr.Core;

public sealed record GradientPreset(string Id, string Name, Gradient Gradient, string Category = "Минимализм");

public static class GradientPresets
{
    public static ReadOnlyCollection<GradientPreset> All { get; } = Array.AsReadOnly<GradientPreset>(
    [
        Make("iris", "Ирис", 138, ("#4239D2", 0), ("#A345DB", 52), ("#FFA171", 100)),
        Make("dawn", "Рассвет", 120, ("#6A35B9", 0), ("#FF6F7D", 57), ("#FFBC70", 100)),
        Make("lagoon", "Лагуна", 140, ("#0C447B", 0), ("#087F8C", 49), ("#76E2B3", 100)),
        Make("mint", "Мята", 126, ("#156A62", 0), ("#88D8A4", 63), ("#E4F4B0", 100)),
        Make("peach", "Персик", 135, ("#F581A8", 0), ("#FFCEA1", 100)),
        Make("midnight", "Полночь", 160, ("#161431", 0), ("#334483", 58), ("#8075DE", 100)),
        Design("moss", "Мох и иней", "Природа", GradientKind.Multiple, "102D38 1C7168 AACA95 F6ECB1"),
        Design("field", "Полынь", "Природа", GradientKind.Wave, "273724 678859 C9D399 F7DEAF", 152),
        Design("birch", "Берёзовый сок", "Природа", GradientKind.Radial, "FAF5CC 9DBD71 126D54"),
        Design("sun", "Абрикос", "Закаты", GradientKind.Mirror, "FFF3B7 FF916F B74C86 363477", 173),
        Design("dunes", "Сахара", "Закаты", GradientKind.Mesh, "422657 CD5971 FF955D FFD997"),
        Design("gold", "Золотой час", "Закаты", GradientKind.Linear, "251645 7554B3 EE7774 F9D571", 192),
        Design("tide", "Прилив", "Океан", GradientKind.Wave, "092654 1263AC 18CCBE CFF7DA", 130),
        Design("reef", "Кораллы", "Океан", GradientKind.Multiple, "003D5C 0B9FAD 80E1CB F7887F"),
        Design("arctic", "Айсберг", "Океан", GradientKind.Diamond, "E2FFFC 87D7EC 316087", 29),
        Design("nebula", "Туманность", "Космос", GradientKind.Mesh, "15122E 6A42B9 FA798B 0B2750 22B5D4"),
        Design("eclipse", "Затмение", "Космос", GradientKind.Radial, "0D0E24 362667 F792A9 372758 101731"),
        Design("milky", "Млечный Путь", "Космос", GradientKind.Spiral, "091433 312D78 8C71BE B8DFFF 091433"),
        Design("lime", "Лайм", "Неон", GradientKind.Mirror, "DDFF51 37E486 062643", 145),
        Design("current", "Высокое напряжение", "Неон", GradientKind.Conic, "4011A3 B554FA FF3888 07DFFF 4011A3"),
        Design("laser", "Лазер", "Неон", GradientKind.Diamond, "E6FFFD 33E2FF 7242F6 1D1047", 68),
        Design("cream", "Крем", "Пастельные", GradientKind.Multiple, "FFE8CE FFA9C7 D9C0FA BBF0DF"),
        Design("silk", "Шёлк", "Пастельные", GradientKind.Wave, "DBD6FE FBCAD4 FFF4CF", 161),
        Design("breeze", "Облако", "Пастельные", GradientKind.Radial, "FFF6D1 F3D5E3 9FCFF7"),
        Design("sand", "Песок", "Минимализм", GradientKind.Linear, "F5EFDF B58D76", 70),
        Design("slate", "Графит", "Тёмные", GradientKind.Linear, "14151B 3C4254", 135),
        Design("wine", "Гранат", "Тёмные", GradientKind.Radial, "832152 35152F 170D1D"),
        Design("jade", "Малахит", "Тёмные", GradientKind.Mesh, "16192A 134032 15826F 0C172C"),
        Design("prism", "Призма", "Абстрактные", GradientKind.Conic, "6F40DC FF8174 FFE1AA 29D1CD 6F40DC"),
        Design("paper", "Оригами", "Абстрактные", GradientKind.Mesh, "772CD0 B883FB FF9C6B FF6A8D 4921BC"),
        Design("shell", "Раковина", "Абстрактные", GradientKind.Spiral, "321061 FF776B FFE5A1 321061", 28),
        Design("aurora", "Северное сияние", "Анимированные", GradientKind.Multiple, "0A1747 0653BF 00D6CF CF77F6", 0, MotionKind.Nodes),
        Design("pulse", "Дыхание", "Анимированные", GradientKind.Radial, "FFD5CA EF647B 7E37B6 271542", 0, MotionKind.Pulse),
        Design("ribbon", "Лента", "Анимированные", GradientKind.Wave, "281C60 6F67E8 F673DF FFC289", 135, MotionKind.Wave),
        Design("flow", "Течение", "Анимированные", GradientKind.Mesh, "5C25C7 E65AFF FF9876 67D9FA", 0, MotionKind.Combined)
    ]);

    public static Gradient Default => All[0].Gradient;

    public static GradientPreset? Find(string id) =>
        All.FirstOrDefault(preset => string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase));

    private static GradientPreset Design(string id, string name, string category, GradientKind kind,
        string colors, int angle = 135, MotionKind motion = MotionKind.Rotation)
    {
        string[] hex = colors.Split(' ');
        var stops = hex.Select((h, i) => new ColorStop(RgbColor.Parse(h), Gradient.Percent(i, hex.Length)));
        return new(id, name, new Gradient(angle, stops, new Shape(kind), new Motion(motion)), category);
    }

    private static GradientPreset Make(string id, string name, int angle, params (string Hex, int Position)[] stops) =>
        new(id, name, new Gradient(angle, stops.Select(stop => new ColorStop(RgbColor.Parse(stop.Hex), stop.Position))));
}
