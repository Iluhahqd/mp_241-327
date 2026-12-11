using System.Text.Json;
using AutoPulse.Core;

namespace AutoPulse.Desktop;

internal sealed record Preferences(bool Light = false, int Days = 90, DrivingPace Pace = DrivingPace.Typical)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "AutoPulse", "settings.json");

    public static Preferences Load()
    {
        try
        {
            var info = new FileInfo(FilePath);
            if (!info.Exists || info.Length > 16 * 1024)
                return new Preferences();

            var stored = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath));
            if (stored is not null && stored.Days is 30 or 90 or 180 && Enum.IsDefined(stored.Pace))
                return stored;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Use defaults if preferences are unavailable.
        }

        return new Preferences();
    }

    public Task SaveAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        return AtomicTextFile.WriteAsync(FilePath, JsonSerializer.Serialize(this) + "\n");
    }
}
