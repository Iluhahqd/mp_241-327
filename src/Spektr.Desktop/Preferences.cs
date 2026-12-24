using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Styling;
using Spektr.Core;

namespace Spektr.Desktop;

internal enum ThemeChoice { System, Light, Dark }
internal enum PreviewMode { Phone, Canvas }

internal sealed record Preferences(ThemeChoice Theme = ThemeChoice.Dark, PreviewMode Preview = PreviewMode.Canvas)
{
    internal static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spektr");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [JsonIgnore]
    public ThemeVariant Variant => Theme switch
    {
        ThemeChoice.Light => ThemeVariant.Light,
        ThemeChoice.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };

    public static Preferences Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new Preferences();

            using var stream = File.OpenRead(FilePath);
            if (stream.Length <= 16 * 1024 && JsonSerializer.Deserialize<Preferences>(stream, Json) is { } saved)
            {
                return new Preferences(
                    Enum.IsDefined(saved.Theme) ? saved.Theme : ThemeChoice.System,
                    Enum.IsDefined(saved.Preview) ? saved.Preview : PreviewMode.Phone);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged preferences file must not prevent the editor from opening.
        }

        return new Preferences();
    }

    public Task SaveAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        return AtomicFile.WriteTextAsync(FilePath, JsonSerializer.Serialize(this, Json) + "\n");
    }
}
