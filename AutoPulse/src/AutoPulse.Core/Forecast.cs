namespace AutoPulse.Core;

public enum DrivingPace { Calm, Typical, Busy }
public enum DueReason { Calendar, Odometer, Both, Unknown }

public sealed record ForecastItem(MaintenancePlan Plan, DateOnly? Date, DueReason Reason)
{
    public bool IsWithin(DateOnly through) => Date is { } date && date <= through;
}

public sealed record ForecastResult(
    DateOnly AsOf, DateOnly Through, JournalEntry? LatestReading,
    decimal? BaselineKmPerDay, decimal? ScenarioKmPerDay, IReadOnlyList<ForecastItem> Items)
{
    public decimal Reserve => Items.Where(item => item.IsWithin(Through)).Sum(item => item.Plan.Budget);
}

public interface IMaintenanceForecast
{
    ForecastResult Calculate(Journal journal, DateOnly asOf, int days, DrivingPace pace);
}

public sealed class MaintenanceForecast : IMaintenanceForecast
{
    public ForecastResult Calculate(Journal journal, DateOnly asOf, int days, DrivingPace pace)
    {
        if (days is < 1 or > 365)
            throw new ArgumentOutOfRangeException(nameof(days), "Горизонт прогноза должен быть от 1 до 365 дней.");

        var factor = pace switch
        {
            DrivingPace.Calm => .6m,
            DrivingPace.Typical => 1m,
            DrivingPace.Busy => 1.4m,
            _ => throw new ArgumentOutOfRangeException(nameof(pace))
        };

        // Для каждого дня берём наибольший пробег. Journal уже отсортировал записи.
        var readings = journal.Entries.Where(entry => entry.Date <= asOf)
            .GroupBy(entry => entry.Date).Select(day => day.Last()).ToArray();
        var latest = readings.LastOrDefault();
        var first = latest is null ? null : readings.FirstOrDefault(entry =>
            entry.Date < latest.Date && latest.Date.DayNumber - entry.Date.DayNumber <= 90);
        decimal? baseline = first is null || latest is null ? null
            : ((decimal)latest.Odometer - first.Odometer) / (latest.Date.DayNumber - first.Date.DayNumber);

        var scenario = baseline * factor;
        var through = AddDays(asOf, days) ?? DateOnly.MaxValue;
        var items = journal.Plans.Select(plan => Predict(plan, latest, asOf, baseline, scenario))
            .OrderBy(item => item.Date is null)
            .ThenBy(item => item.Date)
            .ThenBy(item => item.Plan.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new ForecastResult(asOf, through, latest, baseline, scenario, Array.AsReadOnly(items));
    }

    private static ForecastItem Predict(MaintenancePlan plan, JournalEntry? latest, DateOnly asOf,
        decimal? baseline, decimal? scenario)
    {
        var calendar = plan.IntervalDays is { } intervalDays ? AddDays(plan.LastDate, intervalDays) : null;
        var mileage = MileageDueDate(plan, latest, asOf, baseline, scenario);

        return (calendar, mileage) switch
        {
            (null, null) => new ForecastItem(plan, null, DueReason.Unknown),
            (null, { } date) => new ForecastItem(plan, date, DueReason.Odometer),
            ({ } date, null) => new ForecastItem(plan, date, DueReason.Calendar),
            ({ } calendarDate, { } mileageDate) when calendarDate == mileageDate =>
                new ForecastItem(plan, calendarDate, DueReason.Both),
            ({ } calendarDate, { } mileageDate) when calendarDate < mileageDate =>
                new ForecastItem(plan, calendarDate, DueReason.Calendar),
            _ => new ForecastItem(plan, mileage, DueReason.Odometer)
        };
    }

    private static DateOnly? MileageDueDate(MaintenancePlan plan, JournalEntry? latest, DateOnly asOf,
        decimal? baseline, decimal? scenario)
    {
        if (plan.IntervalKm is not { } interval || latest is null)
            return null;

        // В регламенте может быть более свежая отметка, чем в журнале расходов.
        var useService = plan.LastDate > latest.Date ||
            plan.LastDate == latest.Date && plan.LastOdometer > latest.Odometer;
        var lastDate = useService ? plan.LastDate : latest.Date;
        var lastKm = useService ? plan.LastOdometer : latest.Odometer;
        var remaining = plan.LastOdometer + interval - lastKm;
        if (remaining <= 0)
            return lastDate;
        if (baseline is not > 0 || scenario is not > 0)
            return null;

        // Сценарий влияет только на будущие поездки. Прошедшие дни считаем по обычному темпу.
        var remainingToday = remaining - baseline.Value * (asOf.DayNumber - lastDate.DayNumber);
        return remainingToday <= 0
            ? AddDays(lastDate, decimal.Ceiling(remaining / baseline.Value))
            : AddDays(asOf, decimal.Ceiling(remainingToday / scenario.Value));
    }

    private static DateOnly? AddDays(DateOnly date, decimal days) =>
        days <= DateOnly.MaxValue.DayNumber - date.DayNumber ? date.AddDays((int)days) : null;
}
