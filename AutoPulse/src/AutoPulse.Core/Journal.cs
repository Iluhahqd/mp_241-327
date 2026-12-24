using System.Collections.ObjectModel;

namespace AutoPulse.Core;

public enum JournalCategory { Fuel, Service, Repair, Insurance, Other }

public sealed record JournalEntry(
    Guid Id, DateOnly Date, int Odometer, JournalCategory Category, string Title, decimal Amount, string? Part = null);

public sealed record MaintenancePlan(
    Guid Id, string Title, DateOnly LastDate, int LastOdometer, int? IntervalDays, int? IntervalKm, decimal Budget,
    Guid? LastEntryId = null, string? Part = null);

public sealed partial class Journal
{
    public const int MaxOdometer = 9_999_999;
    public const int MaxIntervalDays = 3_650;
    public const int MaxIntervalKm = 1_000_000;
    public const decimal MaxAmount = 999_999_999.99m;
    public static DateOnly FirstDate { get; } = new(1900, 1, 1);

    public Journal(string car, IEnumerable<JournalEntry> entries, IEnumerable<MaintenancePlan> plans, Garage? garage = null)
    {
        Car = Text(car, 70, "Название автомобиля");

        var entryList = entries.Take(10_001).OrderBy(entry => entry.Date)
            .ThenBy(entry => entry.Odometer).ToArray();
        if (entryList.Length > 10_000)
            throw new ArgumentException("Журнал поддерживает до 10 000 записей.");
        if (entryList.Select(entry => entry.Id).Distinct().Count() != entryList.Length)
            throw new ArgumentException("Идентификаторы записей повторяются.");

        int previousMaximum = 0;
        foreach (var day in entryList.GroupBy(entry => entry.Date))
        {
            foreach (var entry in day)
                ValidateEntry(entry);
            if (day.First().Odometer < previousMaximum)
                throw new ArgumentException("Пробег не может уменьшаться между разными датами.");
            previousMaximum = day.Last().Odometer;
        }

        var planList = plans.Take(201).ToArray();
        if (planList.Length > 200)
            throw new ArgumentException("Регламент поддерживает до 200 работ.");
        if (planList.Select(plan => plan.Id).Distinct().Count() != planList.Length)
            throw new ArgumentException("Идентификаторы работ повторяются.");

        var entriesById = entryList.ToDictionary(entry => entry.Id);
        foreach (var plan in planList)
        {
            ValidatePlan(plan);
            if (plan.LastEntryId is { } id &&
                (!entriesById.TryGetValue(id, out var entry) || entry.Category != JournalCategory.Service ||
                 entry.Date != plan.LastDate || entry.Odometer != plan.LastOdometer))
                throw new ArgumentException("Работа ссылается на несовместимую запись о выполнении.");
        }

        Garage = garage ?? new Garage();
        Garage.Validate(entriesById);
        Entries = Array.AsReadOnly(entryList);
        Plans = Array.AsReadOnly(planList);
    }

    public string Car { get; }
    public Garage Garage { get; }
    public ReadOnlyCollection<JournalEntry> Entries { get; }
    public ReadOnlyCollection<MaintenancePlan> Plans { get; }

    public static Journal Empty(string car) => new(car, [], []);

    public Journal WithCar(string car) => new(car, Entries, Plans, Garage);

    public Journal Put(JournalEntry entry) => new(Car, ReplaceOrAppend(Entries, entry, item => item.Id),
        Plans.Select(plan => plan.LastEntryId == entry.Id
            ? plan with { LastDate = entry.Date, LastOdometer = entry.Odometer }
            : plan), Garage);

    public Journal Put(MaintenancePlan plan) => new(Car, Entries, ReplaceOrAppend(Plans, plan, item => item.Id), Garage);

    public Journal RemoveEntry(Guid id) => new(Car, Entries.Where(entry => entry.Id != id),
        Plans.Select(plan => plan.LastEntryId == id ? plan with { LastEntryId = null } : plan),
        Garage with
        {
            Repairs = Garage.Repairs.ConvertAll(r => r.EntryId == id ? r with { EntryId = null } : r)
        });

    public Journal RemovePlan(Guid id) => new(Car, Entries, Plans.Where(plan => plan.Id != id), Garage);

    public Journal Complete(Guid planId, JournalEntry entry)
    {
        var plan = Plans.FirstOrDefault(plan => plan.Id == planId)
            ?? throw new ArgumentException("Работа отсутствует в регламенте.");

        if (entry.Category != JournalCategory.Service)
            throw new ArgumentException("Выполненная работа должна иметь категорию «ТО».");
        if (entry.Date < plan.LastDate || entry.Odometer < plan.LastOdometer ||
            entry.Date == plan.LastDate && entry.Odometer == plan.LastOdometer)
            throw new ArgumentException("Дата и пробег должны относиться к новому выполнению работы.");
        if (Entries.Any(existing => existing.Id == entry.Id))
            throw new ArgumentException("Такая запись уже есть в журнале.");

        var next = plan with { LastDate = entry.Date, LastOdometer = entry.Odometer, LastEntryId = entry.Id };
        return new Journal(Car, Entries.Append(entry), ReplaceOrAppend(Plans, next, item => item.Id), Garage);
    }

    private static IEnumerable<T> ReplaceOrAppend<T>(IEnumerable<T> items, T value, Func<T, Guid> idOf)
    {
        var replaced = false;
        foreach (var item in items)
        {
            if (idOf(item) != idOf(value))
                yield return item;
            else
            {
                yield return value;
                replaced = true;
            }
        }

        if (!replaced)
            yield return value;
    }

    private static void ValidateEntry(JournalEntry entry)
    {
        if (entry.Id == Guid.Empty || !Enum.IsDefined(entry.Category))
            throw new ArgumentException("У записи некорректный идентификатор или категория.");

        if (entry.Part is not null) Parts.Get(entry.Part);
        Text(entry.Title, 100, "Описание записи");
        ValidateReading(entry.Date, entry.Odometer);
        ValidateAmount(entry.Amount);
    }

    private static void ValidatePlan(MaintenancePlan plan)
    {
        if (plan.Id == Guid.Empty)
            throw new ArgumentException("У работы некорректный идентификатор.");

        if (plan.Part is not null) Parts.Get(plan.Part);
        Text(plan.Title, 100, "Название работы");
        ValidateReading(plan.LastDate, plan.LastOdometer);
        ValidateAmount(plan.Budget);
        if (plan.IntervalDays is null && plan.IntervalKm is null)
            throw new ArgumentException("Укажите интервал обслуживания в днях или километрах.");
        if (plan.IntervalDays is < 1 or > MaxIntervalDays || plan.IntervalKm is < 1 or > MaxIntervalKm)
            throw new ArgumentException("Интервал должен быть от 1 до 3650 дней или от 1 до 1 000 000 км.");
    }

    internal static string Text(string? value, int max, string name)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0 || text.Length > max || text.Any(char.IsControl))
            throw new ArgumentException($"Поле «{name}» должно содержать от 1 до {max} символов.");
        return text;
    }

    private static void ValidateReading(DateOnly date, int odometer)
    {
        if (date < FirstDate || odometer is < 0 or > MaxOdometer)
            throw new ArgumentException("Укажите дату начиная с 1900 года и пробег от 0 до 9 999 999 км.");
    }

    internal static void ValidateAmount(decimal amount)
    {
        if (amount < 0 || amount > MaxAmount || decimal.Round(amount, 2) != amount)
            throw new ArgumentException("Сумма должна быть от 0 до 999 999 999,99 ₽, с точностью до копеек.");
    }
}

public sealed class JournalSession(Journal initial)
{
    private Journal _saved = initial;

    public Journal Current { get; private set; } = initial;
    public string? Path { get; private set; }
    public bool IsDirty => !ReferenceEquals(_saved, Current);
    public event EventHandler? Changed;

    public void Change(Journal journal)
    {
        Current = journal;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void StartNew(Journal journal)
    {
        Path = null;
        Change(journal);
    }

    public void Open(Journal journal, string? path)
    {
        Current = _saved = journal;
        Path = path;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void MarkSaved(Journal snapshot, string path)
    {
        _saved = snapshot;
        Path = path;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
