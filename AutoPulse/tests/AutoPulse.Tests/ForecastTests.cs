using AutoPulse.Core;
using Xunit;

namespace AutoPulse.Tests;

public sealed class ForecastTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);
    private readonly MaintenanceForecast _forecast = new();

    [Theory]
    [InlineData(DrivingPace.Calm, 30, 10500, 37)]
    [InlineData(DrivingPace.Typical, 50, 14000, 22)]
    [InlineData(DrivingPace.Busy, 70, 14000, 16)]
    public void DrivingScenariosMoveMileageDueDateAndCanChangeReserve(
        DrivingPace pace, int rate, int reserve, int oilDays)
    {
        var result = _forecast.Calculate(DemoJournal.Create(Today), Today, 90, pace);

        Assert.Equal(rate, result.ScenarioKmPerDay);
        Assert.Equal(reserve, result.Reserve);
        var oil = Assert.Single(result.Items, item => item.Plan.Title == "Замена масла");
        Assert.Equal(Today.AddDays(oilDays), oil.Date);
        Assert.Equal(DueReason.Odometer, oil.Reason);
        var tires = Assert.Single(result.Items, item => item.Plan.Title == "Смена шин");
        Assert.Equal(Today.AddDays(25), tires.Date);
        Assert.Equal(DueReason.Calendar, tires.Reason);
    }

    [Fact]
    public void CalendarCanWinAgainstMileage()
    {
        var plan = new MaintenancePlan(Guid.NewGuid(), "Регламент", Today.AddDays(-8), 0, 10, 20_000, 1250m);
        var journal = new Journal("Авто", [Reading(-4, 100), Reading(-1, 200)], [plan]);

        var forecast = _forecast.Calculate(journal, Today, 90, DrivingPace.Busy);
        var item = Assert.Single(forecast.Items);
        Assert.Equal(Today.AddDays(2), item.Date);
        Assert.Equal(DueReason.Calendar, item.Reason);
    }

    [Fact]
    public void InsufficientReadingsKeepMileageDateUnknownAndCalendarStillWorks()
    {
        var mileageOnly = new MaintenancePlan(Guid.NewGuid(), "Масло", Today.AddDays(-7), 0, null, 500, 600m);
        var calendar = new MaintenancePlan(Guid.NewGuid(), "Документы", Today.AddDays(-9), 0, 7, null, 200m);
        var journal = new Journal("Авто", [Reading(-1, 100)], [mileageOnly, calendar]);

        var forecast = _forecast.Calculate(journal, Today, 30, DrivingPace.Typical);

        Assert.Null(forecast.BaselineKmPerDay);
        Assert.Equal(200m, forecast.Reserve);
        Assert.Equal(Today.AddDays(-2), forecast.Items[0].Date);
        Assert.Null(forecast.Items[1].Date);
        Assert.Equal(DueReason.Unknown, forecast.Items[1].Reason);
    }

    [Fact]
    public void AlreadyReachedMileageUsesTheObservedDateRegardlessOfScenario()
    {
        var plan = new MaintenancePlan(Guid.NewGuid(), "Масло", Today.AddDays(-100), 0, null, 100, 300m);
        var journal = new Journal("Авто", [Reading(-2, 120)], [plan]);

        var forecast = _forecast.Calculate(journal, Today, 30, DrivingPace.Calm);
        Assert.Equal(Today.AddDays(-2), Assert.Single(forecast.Items).Date);
        Assert.Equal(300m, forecast.Reserve);
    }

    [Fact]
    public void AScenarioDoesNotChangeHistoricalMileageProjection()
    {
        var plan = new MaintenancePlan(Guid.NewGuid(), "Масло", Today.AddDays(-90), 0, null, 240, 300m);
        var journal = new Journal("Авто", [Reading(-20, 100), Reading(-10, 200)], [plan]);

        var calm = _forecast.Calculate(journal, Today, 90, DrivingPace.Calm);
        var busy = _forecast.Calculate(journal, Today, 90, DrivingPace.Busy);

        Assert.Equal(Today.AddDays(-6), Assert.Single(calm.Items).Date);
        Assert.Equal(calm.Items[0].Date, busy.Items[0].Date);
    }

    [Fact]
    public void MultipleReadingsPerDayUseTheMaximum()
    {
        var journal = new Journal("Авто",
            [Reading(-10, 100), Reading(-10, 200), Reading(-1, 290), Reading(2, 500)], []);

        var forecast = _forecast.Calculate(journal, Today, 90, DrivingPace.Typical);

        Assert.Equal(10m, forecast.BaselineKmPerDay);
        Assert.Equal(290, forecast.LatestReading!.Odometer);
    }

    [Fact]
    public void CompletingAWorkAddsAnExpenseAndResetsTheInterval()
    {
        var journal = DemoJournal.Create(Today);
        var plan = journal.Plans.First();
        var entry = new JournalEntry(Guid.NewGuid(), Today, 63_500, JournalCategory.Service, plan.Title, 7_000m);

        var completed = journal.Complete(plan.Id, entry);

        Assert.Equal(entry, completed.Entries[^1]);
        Assert.Equal(journal.Entries.Count + 1, completed.Entries.Count);
        Assert.Equal(plan with { LastDate = Today, LastOdometer = 63_500, LastEntryId = entry.Id }, completed.Plans[0]);
        var next = Assert.Single(_forecast.Calculate(completed, Today, 90, DrivingPace.Typical).Items,
            item => item.Plan.Id == plan.Id);
        Assert.False(next.IsWithin(Today.AddDays(90)));
    }

    [Fact]
    public void CorrectingACompletionUpdatesItsMaintenanceRule()
    {
        var journal = DemoJournal.Create(Today);
        var plan = journal.Plans[0];
        var entry = new JournalEntry(Guid.NewGuid(), Today, 63_500, JournalCategory.Service, plan.Title, 7000m);
        var completed = journal.Complete(plan.Id, entry);
        var corrected = completed.Put(entry with { Date = Today.AddDays(-1), Odometer = 63_450 });
        Assert.Equal(Today.AddDays(-1), corrected.Plans[0].LastDate);
        Assert.Equal(63_450, corrected.Plans[0].LastOdometer);

        var removed = corrected.RemoveEntry(entry.Id);
        Assert.Null(removed.Plans[0].LastEntryId);
        Assert.Equal(63_450, removed.Plans[0].LastOdometer);
    }

    [Fact]
    public void OdometerCannotDecreaseBetweenDates()
    {
        var journal = Journal.Empty("Авто").Put(Reading(-7, 1_000));

        Assert.Throws<ArgumentException>(() => journal.Put(Reading(-3, 900)));
        Assert.Single(journal.Entries);
    }

    [Fact]
    public void ARecentServiceReadingOverridesAnOlderOdometerEstimate()
    {
        var plan = new MaintenancePlan(Guid.NewGuid(), "Осмотр", Today, 550, null, 250, 1500m);
        var journal = new Journal("Авто", [Reading(-20, 100), Reading(-10, 500)], [plan]);

        var forecast = _forecast.Calculate(journal, Today, 30, DrivingPace.Typical);
        Assert.Equal(Today.AddDays(7), Assert.Single(forecast.Items).Date);
    }

    private static JournalEntry Reading(int days, int odometer) =>
        new(Guid.NewGuid(), Today.AddDays(days), odometer, JournalCategory.Other, "Показание", 0);
}
