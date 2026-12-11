using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace AutoPulse.Core;

public static class JournalFile
{
    private const int SchemaVersion = 1;
    private const int MaxFileSize = 12 * 1024 * 1024;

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
            throw new InvalidDataException("Файл журнала больше 12 МБ.");

        var document = await JsonSerializer.DeserializeAsync<Document>(stream, Options, cancellationToken);
        if (document is null || document.Version != SchemaVersion)
            throw new InvalidDataException("Версия файла автожурнала не поддерживается.");
        if (document.Entries is null || document.Plans is null ||
            document.Entries.Any(entry => entry is null) || document.Plans.Any(plan => plan is null))
            throw new InvalidDataException("Файл содержит неполные данные журнала.");

        return new Journal(document.Car, document.Entries, document.Plans);
    }

    public static Task WriteAsync(string path, Journal journal, CancellationToken cancellationToken = default)
    {
        var document = new Document(SchemaVersion, journal.Car, journal.Entries.ToArray(), journal.Plans.ToArray());
        return AtomicTextFile.WriteAsync(path, JsonSerializer.Serialize(document, Options) + "\n", cancellationToken);
    }

    private sealed record Document(int Version, string Car, JournalEntry[] Entries, MaintenancePlan[] Plans);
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
