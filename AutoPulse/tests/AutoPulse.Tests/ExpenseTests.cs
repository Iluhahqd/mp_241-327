using AutoPulse.Core;
using Xunit;

namespace AutoPulse.Tests;

public sealed class ExpenseTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Fact]
    public void ReportUsesInclusiveDatesAndMeasuredDistance()
    {
        var journal = Journal.Empty("Авто")
            .Put(Entry(-30, 800, 500))
            .Put(Entry(-29, 1000, 301))
            .Put(Entry(0, 1200, 200))
            .Put(Entry(1, 1500, 800));

        var report = new ExpenseReport(journal, Today, 30);
        Assert.Equal(501m, report.Total);
        Assert.Equal(200, report.Distance);
        Assert.Equal(2.51m, report.CostPerKm);
        Assert.Equal(2, Assert.Single(report.Categories).Count);
    }

    [Fact]
    public void MissingDistanceDoesNotInventACostPerKilometre()
    {
        var journal = Journal.Empty("Авто");
        var empty = new ExpenseReport(journal, Today);
        Assert.Empty(empty.Entries);
        Assert.Null(empty.CostPerKm);

        var parked = journal.Put(Entry(-3, 500, 400)).Put(Entry(0, 500, 110));
        Assert.Null(new ExpenseReport(parked, Today).CostPerKm);
    }

    [Fact]
    public void NewJournalNeedsSavingEvenBeforeFirstExpense()
    {
        var session = new JournalSession(DemoJournal.Create(Today));
        session.StartNew(Journal.Empty("Веста"));
        Assert.True(session.IsDirty);
        Assert.Null(session.Path);
        session.MarkSaved(session.Current, "journal.json");
        Assert.False(session.IsDirty);
    }

    private static JournalEntry Entry(int days, int odometer, decimal amount) =>
        new(Guid.NewGuid(), Today.AddDays(days), odometer, JournalCategory.Fuel, "Топливо", amount);
}
