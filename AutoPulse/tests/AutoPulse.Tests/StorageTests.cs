using System.Text.Json;
using AutoPulse.Core;
using Xunit;

namespace AutoPulse.Tests;

public sealed class StorageTests
{
    [Fact]
    public async Task JsonRoundTripKeepsTheCarExpensesAndMaintenanceRules()
    {
        var folder = Directory.CreateTempSubdirectory("autopulse-test-");
        try
        {
            var path = Path.Combine(folder.FullName, "demo.autopulse.json");
            var original = DemoJournal.Create(new DateOnly(2026, 12, 11));
            await JournalFile.WriteAsync(path, original);
            var changed = original.WithCar("Лада Веста");
            await JournalFile.WriteAsync(path, changed);

            var restored = await JournalFile.ReadAsync(path);
            Assert.True(restored.Garage.Example);
            Assert.Equal(changed.Car, restored.Car);
            Assert.Equal(changed.Entries.ToArray(), restored.Entries.ToArray());
            Assert.Equal(changed.Plans.ToArray(), restored.Plans.ToArray());
            Assert.Single(folder.EnumerateFiles());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task MissingJournalContentFailsValidation()
    {
        var folder = Directory.CreateTempSubdirectory("autopulse-invalid-");
        try
        {
            var path = Path.Combine(folder.FullName, "broken.autopulse.json");
            await File.WriteAllTextAsync(path, """{"version":1,"car":"Лада","entries":[]}""");

            await Assert.ThrowsAsync<JsonException>(() => JournalFile.ReadAsync(path));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
