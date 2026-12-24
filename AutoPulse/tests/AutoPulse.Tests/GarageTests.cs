using AutoPulse.Core;
using Xunit;

namespace AutoPulse.Tests;

public class GarageTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);
    private readonly Repair _dent = new(Guid.NewGuid(), "doorFL", Today, "Вмятина", 2, "Рихтовка",
        Standard: new Quote(2000, 1000, 300, 100, 50.25m));

    [Fact]
    public async Task LegacyFileKeepsWorkshopThroughOrdinaryEdits()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, """
                {"version":1,"car":"Лада","entries":[
                  {"id":"7fd06e59-9b7f-4449-a932-7ee020212243","date":"2020-01-01","odometer":10,
                   "category":"service","title":"ТО","amount":350}],
                 "plans":[{"id":"687ef575-9b9f-446f-b8eb-bdad991c6289","title":"ТО",
                   "lastDate":"2020-01-01","lastOdometer":10,"intervalDays":365,"intervalKm":null,
                   "budget":1000,"lastEntryId":"7fd06e59-9b7f-4449-a932-7ee020212243"}]}
                """);
            var old = await JournalFile.ReadAsync(file);
            Assert.Equal(RimDesign.Factory, old.Garage.RimDesign);
            var inspection = new Inspection(Guid.NewGuid(), "Другая машина", Today, BodyStyle.Hatchback, []);
            var report = inspection.Put(new Finding("hood", "Коррозия", 146, "Справа", 990, null));
            var garage = old.Garage.Put(_dent).Put(report) with { Year = 2020, Body = BodyStyle.Crossover, RimDesign = RimDesign.FiveSpoke, Shopping = ["hood"] };
            var journal = old.WithGarage(garage).WithCar("Лада Веста")
                .Put(new JournalEntry(Guid.NewGuid(), Today, 20, JournalCategory.Fuel, "Бензин", 45));
            await JournalFile.WriteAsync(file, journal);
            var restored = await JournalFile.ReadAsync(file);
            Assert.Equal(_dent, Assert.Single(restored.Garage.Repairs));
            Assert.Equal(990, Assert.Single(restored.Garage.Inspections).Total);
            Assert.Equal(395, new ExpenseReport(restored, Today).Total);
            Assert.Equal(restored.Entries[0].Id, restored.Plans[0].LastEntryId);
            Assert.Equal("hood", Assert.Single(restored.Garage.Shopping));
            Assert.Equal(BodyStyle.Crossover, restored.Garage.Body);
            Assert.Equal(RimDesign.FiveSpoke, restored.Garage.RimDesign);
            Assert.Equal("Лада Веста", restored.Car);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void OnlyActualExpenseCountsOnceAndRemovalReopensWork()
    {
        var car = Journal.Empty("Car").WithGarage(new Garage().Put(_dent.WithPrice(0, new Quote(0, 1000, 0, 0, 100))));
        Assert.Equal(3349.75m, car.Garage.Estimate(1));
        Assert.Equal(900, car.Garage.Estimate(0));
        Assert.Equal(0, new ExpenseReport(car, Today).Total);
        var repaired = car.Finish(_dent.Id, Today, 50, 3200);
        Assert.Throws<ArgumentException>(() => repaired.Finish(_dent.Id, Today, 50, 3200));
        Assert.Equal(3200, new ExpenseReport(repaired, Today).Total);
        Assert.Empty(repaired.Garage.Pending);
        var entry = Assert.Single(repaired.Entries);
        var corrected = repaired.Put(entry with { Amount = 3100 });
        Assert.Equal(3100, new ExpenseReport(corrected, Today).Total);
        var removed = corrected.RemoveEntry(entry.Id);
        Assert.Single(removed.Garage.Pending);
        Assert.Empty(removed.Entries);
    }

    [Fact]
    public void InvalidQuoteAndPartsAreRejected()
    {
        var car = Journal.Empty("Car");
        Assert.Throws<ArgumentException>(() => car.WithGarage(new Garage().Put(_dent with { Part = "missing" })));
        Assert.Throws<ArgumentException>(() => car.WithGarage(new Garage().Put(_dent.WithPrice(0, new Quote(5, 1, 0, 0, 8)))));
        Assert.Throws<ArgumentException>(() => car.WithGarage(new Garage().Put(_dent.WithPrice(1, new Quote(0.001m, 0, 0, 0, 0)))));
    }

    [Theory]
    [InlineData(0, "www.avito.ru")]
    [InlineData(1, "www.ozon.ru")]
    [InlineData(2, "market.yandex.ru")]
    [InlineData(3, "yandex.ru")]
    public void SearchUsesJournalIdentity(int site, string host)
    {
        var uri = Parts.Search(Journal.Empty("Марка & Модель").WithGarage(new Garage { Year = 2018 }), "doorFL", site);
        Assert.Equal(host, uri.Host);
        Assert.Contains("Передняя левая дверь Марка & Модель 2018", Uri.UnescapeDataString(uri.Query));
        Assert.DoesNotContain("&", uri.Query);
    }
}
