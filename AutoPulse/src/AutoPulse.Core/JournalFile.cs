using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace AutoPulse.Core;

public static class JournalFile
{
    private const int SchemaVersion = 2;
    private const int MaxFileSize = 64 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic),
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static async Task<Journal> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length > MaxFileSize)
            throw new InvalidDataException("Файл журнала больше 64 МБ.");

        var document = await JsonSerializer.DeserializeAsync<Document>(stream, Options, cancellationToken);
        if (document is null || document.Version is not (1 or SchemaVersion) || document.Version == SchemaVersion && document.Garage is null)
            throw new InvalidDataException("Версия файла автожурнала не поддерживается.");
        if (document.Entries is null || document.Plans is null ||
            document.Entries.Any(entry => entry is null) || document.Plans.Any(plan => plan is null))
            throw new InvalidDataException("Файл содержит неполные данные журнала.");

        return new Journal(document.Car, document.Entries, document.Plans, document.Garage);
    }

    public static Task WriteAsync(string path, Journal journal, CancellationToken cancellationToken = default)
    {
        var document = new Document(SchemaVersion, journal.Car, journal.Entries.ToArray(), journal.Plans.ToArray(), journal.Garage);
        var text = JsonSerializer.Serialize(document, Options) + "\n";
        if (System.Text.Encoding.UTF8.GetByteCount(text) > MaxFileSize)
            throw new InvalidDataException("Размер файла превышает 64 МБ.");
        return AtomicTextFile.WriteAsync(path, text, cancellationToken);
    }

    private sealed record Document(int Version, string Car, JournalEntry[] Entries, MaintenancePlan[] Plans, Garage? Garage = null);
}

public static class AtomicTextFile
{
    public static async Task WriteAsync(string path, string text, CancellationToken cancellationToken = default)
    {
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".autopulse-{Guid.NewGuid():N}.tmp");

        try
        {
            await File.WriteAllTextAsync(temporary, text, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                // Preserve the save error.
            }
            throw;
        }
    }
}
