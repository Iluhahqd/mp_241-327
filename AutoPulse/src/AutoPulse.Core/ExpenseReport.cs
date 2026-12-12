namespace AutoPulse.Core;

public sealed record CategoryTotal(JournalCategory Category, decimal Amount, int Count);

public sealed class ExpenseReport
{
    public ExpenseReport(Journal journal, DateOnly through, int? days = null)
    {
        if (days is < 1 or > 365)
            throw new ArgumentOutOfRangeException(nameof(days), "Период должен быть от 1 до 365 дней.");

        var from = days.HasValue && days.Value <= through.DayNumber + 1
            ? through.AddDays(1 - days.Value) : DateOnly.MinValue;
        var entries = journal.Entries.Where(entry => entry.Date >= from && entry.Date <= through).ToArray();
        Entries = Array.AsReadOnly(entries);
        Total = entries.Sum(entry => entry.Amount);
        Categories = entries.GroupBy(entry => entry.Category)
            .Select(group => new CategoryTotal(group.Key, group.Sum(entry => entry.Amount), group.Count()))
            .OrderByDescending(category => category.Amount)
            .ThenBy(category => category.Category)
            .ToArray();

        // Считаем только расстояние между реальными показаниями за период отчёта.
        if (entries.Length > 1)
            Distance = entries[^1].Odometer - entries[0].Odometer;
    }

    public IReadOnlyList<JournalEntry> Entries { get; }
    public IReadOnlyList<CategoryTotal> Categories { get; }
    public decimal Total { get; }
    public int? Distance { get; }
    public decimal? CostPerKm => Distance is > 0 ? decimal.Round(Total / Distance.Value, 2, MidpointRounding.AwayFromZero) : null;
}
