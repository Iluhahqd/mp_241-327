using System.Globalization;
using System.Text;
using System.Text.Json;
using Spektr.Core;

Console.OutputEncoding = Encoding.UTF8;

try
{
    await RunAsync(args);
    return 0;
}
catch (UsageException error)
{
    Console.Error.WriteLine(error.Message);
    Console.Error.WriteLine("Введите spektr --help для справки.");
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException
    or ArgumentException or JsonException or InvalidDataException)
{
    Console.Error.WriteLine($"Ошибка: {error.Message}");
    return 1;
}

static async Task RunAsync(string[] arguments)
{
    if (arguments is [] or ["help"] or ["--help"] or ["-h"])
    {
        Console.WriteLine("""
            Спектр — редактор градиентов

            spektr presets
            spektr new ФАЙЛ [--preset ID] [--angle 0..360]
            spektr new ФАЙЛ [--angle 0..360] --stop "#RRGGBB@ПОЗИЦИЯ" --stop "#RRGGBB@ПОЗИЦИЯ" ...
            spektr show ФАЙЛ
            spektr sample ФАЙЛ --at ПРОЦЕНТ
            spektr export ФАЙЛ --format css|swiftui|compose [--output ФАЙЛ]

            Позиция точки задаётся целым числом от 0 до 100. Допустимо от 2 до 16 точек.
            Без --output код выводится в терминал.
            """);
        return;
    }

    if (arguments is ["presets"])
    {
        foreach (var preset in GradientPresets.All)
            Console.WriteLine($"{preset.Id,-10} {preset.Name}");
        return;
    }

    if (arguments.Length < 2)
        throw new UsageException("Укажите команду и путь к файлу.");

    var path = arguments[1];
    switch (arguments[0])
    {
        case "new":
            await CreateAsync(path, ReadOptions(arguments[2..], "--preset", "--angle", "--stop"));
            break;
        case "show" when arguments.Length == 2:
            var gradient = await GradientFile.LoadAsync(path);
            Console.WriteLine($"Тип: {gradient.Shape.Kind}");
            Console.WriteLine($"Угол: {gradient.Angle}°");
            foreach (var stop in gradient.Stops)
                Console.WriteLine($"{stop.Color.Hex}  {stop.Position}%");
            break;
        case "sample":
            var options = ReadOptions(arguments[2..], "--at");
            var at = options.GetValueOrDefault("--at")?[0] ?? throw new UsageException("Укажите --at от 0 до 100.");
            var position = ReadInteger(at, 100, "позиция");
            var source = await GradientFile.LoadAsync(path);
            var sample = new ColorSample(source.ColorAt(position));
            Console.WriteLine($"{position}%  {sample.Color.Hex}  RGB({sample.Color.Red}, {sample.Color.Green}, {sample.Color.Blue})");
            Console.WriteLine($"Контраст с чёрным: {sample.BlackContrast:F2}:1, с белым: {sample.WhiteContrast:F2}:1");
            break;
        case "export":
            await ExportAsync(path, ReadOptions(arguments[2..], "--format", "--output"));
            break;
        default:
            throw new UsageException($"Неизвестная команда или лишние параметры: {arguments[0]}.");
    }
}

static Dictionary<string, List<string>> ReadOptions(string[] arguments, params string[] allowed)
{
    var options = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    for (var index = 0; index < arguments.Length; index += 2)
    {
        var name = arguments[index];
        if (!allowed.Contains(name, StringComparer.Ordinal))
            throw new UsageException($"Неизвестный параметр: {name}.");
        if (index + 1 == arguments.Length || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new UsageException($"Укажите значение для {name}.");

        if (!options.TryGetValue(name, out var values))
            options.Add(name, values = []);
        else if (name != "--stop")
            throw new UsageException($"Параметр {name} указывается один раз.");

        values.Add(arguments[index + 1]);
    }
    return options;
}

static async Task CreateAsync(string path, Dictionary<string, List<string>> options)
{
    var palette = options.GetValueOrDefault("--preset")?[0];
    var customStops = options.GetValueOrDefault("--stop");

    if (palette is not null && customStops is not null)
        throw new UsageException("Выберите --preset или задайте собственные точки через --stop.");

    var preset = palette is null ? GradientPresets.Default
        : GradientPresets.Find(palette)?.Gradient ?? throw new UsageException($"Неизвестная палитра: {palette}.");
    var angleText = options.GetValueOrDefault("--angle")?[0];
    var angle = angleText is null ? preset.Angle : ReadInteger(angleText, 360, "угол");
    var stops = customStops is null ? preset.Stops : customStops.Select(ReadStop);
    var gradient = preset.WithAngle(angle).WithStops(stops);
    await GradientFile.SaveAsync(path, gradient);
    Console.WriteLine(Path.GetFullPath(path));
}

static ColorStop ReadStop(string text)
{
    var parts = text.Split('@');
    if (parts is not [var color, var position])
        throw new UsageException($"Точка «{text}» должна быть в формате #RRGGBB@ПОЗИЦИЯ.");

    return new ColorStop(RgbColor.Parse(color), ReadInteger(position, 100, "позиция"));
}

static int ReadInteger(string text, int max, string name) =>
    int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value <= max
        ? value
        : throw new UsageException($"Параметр «{name}» должен быть целым числом от 0 до {max}.");

static async Task ExportAsync(string path, Dictionary<string, List<string>> options)
{
    var format = options.GetValueOrDefault("--format")?[0];
    var exporter = format is null ? null : GradientExport.Find(format);
    if (exporter is null)
        throw new UsageException("Укажите --format css, swiftui или compose.");

    var output = options.GetValueOrDefault("--output")?[0];
    if (output is not null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(output),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        throw new UsageException("Для экспорта укажите другой файл.");

    var gradient = await GradientFile.LoadAsync(path);
    var code = exporter.Export(gradient);
    if (output is null)
        Console.WriteLine(code);
    else
        await AtomicFile.WriteTextAsync(output, code + "\n");
}

sealed class UsageException(string message) : Exception(message);
