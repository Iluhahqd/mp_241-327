using System.Text.Json;
using System.Text.Json.Serialization;

namespace Spektr.Core;

public static class GradientFile
{
    private const int SchemaVersion = 1;
    private const int MaxFileBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static async Task<Gradient> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length > MaxFileBytes)
            throw new InvalidDataException("Размер файла градиента превышает 64 КБ.");

        var document = await JsonSerializer.DeserializeAsync<Document>(stream, Json, cancellationToken);
        if (document is null || document.Version != SchemaVersion)
            throw new InvalidDataException("Версия файла градиента не поддерживается.");
        if (document.Stops is null || document.Stops.Any(stop => stop?.Color is null))
            throw new InvalidDataException("В файле отсутствуют цветовые точки.");

        return new Gradient(document.Angle,
            document.Stops.Select(stop => new ColorStop(RgbColor.Parse(stop!.Color!), stop.Position)));
    }

    public static Task SaveAsync(string path, Gradient gradient, CancellationToken cancellationToken = default)
    {
        var document = new Document(SchemaVersion, gradient.Angle, gradient.Stops
            .Select(stop => new DocumentStop(stop.Color.Hex, stop.Position)).ToArray());
        return AtomicFile.WriteTextAsync(path, JsonSerializer.Serialize(document, Json) + "\n", cancellationToken);
    }

    private sealed record Document(
        [property: JsonRequired] int Version,
        [property: JsonRequired] int Angle,
        [property: JsonRequired] DocumentStop?[]? Stops);

    private sealed record DocumentStop(
        [property: JsonRequired] string? Color,
        [property: JsonRequired] int Position);
}
