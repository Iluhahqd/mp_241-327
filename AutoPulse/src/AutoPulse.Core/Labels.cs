using System.Globalization;

namespace AutoPulse.Core;

public static class Labels
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Money(decimal amount) => $"{amount.ToString("N" + (amount % 1 == 0 ? "0" : "2"), Russian)} ₽";
    public static string Percent(decimal percent) => percent.ToString("0.#", Russian) + "%";
    public static string Distance(int km) => $"{km.ToString("N0", Russian)} км";
    public static string Rate(decimal rate) => rate.ToString("0.#", Russian) + " км/день";
    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", Russian);

    public static string Category(JournalCategory category) => category switch
    {
        JournalCategory.Fuel => "Топливо",
        JournalCategory.Service => "ТО",
        JournalCategory.Repair => "Ремонт",
        JournalCategory.Insurance => "Страховка",
        _ => "Прочее"
    };

    public static string Reason(DueReason reason) => reason switch
    {
        DueReason.Calendar => "По календарю",
        DueReason.Odometer => "По пробегу · оценка",
        DueReason.Both => "По календарю и пробегу",
        _ => "Нужны записи о пробеге"
    };

    public static string Period(MaintenancePlan plan)
    {
        var limits = new List<string>();
        if (plan.IntervalDays is { } days)
            limits.Add($"{days} дн.");
        if (plan.IntervalKm is { } km)
            limits.Add(Distance(km));
        return string.Join(" или ", limits);
    }
}
