using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace AutoPulse.Core;

public enum RimDesign { Factory, FiveSpoke, MultiSpoke }
public enum BodyStyle { Sedan, Hatchback, Crossover }

public sealed record Quote(decimal Parts, decimal Labour, decimal Materials, decimal Extra, decimal Discount)
{
    [JsonIgnore] public decimal Total => Parts + Labour + Materials + Extra - Discount;

    internal void Validate()
    {
        foreach (var cost in new[] { Parts, Labour, Materials, Extra, Discount })
            Journal.ValidateAmount(cost);
        if (Total < 0)
            throw new ArgumentException("Скидка превышает сумму затрат.");
        Journal.ValidateAmount(Total);
    }
}

public sealed record Repair(Guid Id, string Part, DateOnly Date, string Issue, int Severity,
    string Method, string Comment = "", string? Photo = null, Guid? EntryId = null,
    Quote? Economy = null, Quote? Standard = null, Quote? Premium = null)
{
    public Quote? Price(int variant) => variant switch
    {
        0 => Economy, 1 => Standard, 2 => Premium, _ => throw new ArgumentOutOfRangeException(nameof(variant))
    };

    public Repair WithPrice(int variant, Quote? price) => variant switch
    {
        0 => this with { Economy = price },
        1 => this with { Standard = price },
        2 => this with { Premium = price },
        _ => throw new ArgumentOutOfRangeException(nameof(variant))
    };
}

public sealed record Finding(string Part, string State, int? Microns, string Comment, decimal? Cost, string? Photo);

public sealed record Inspection(Guid Id, string Car, DateOnly Date, BodyStyle Body, ImmutableList<Finding> Findings)
{
    [JsonIgnore] public decimal Total => Findings.Sum(f => f.Cost ?? 0);
    public Inspection Put(Finding finding) => this with
    {
        Findings = Findings.RemoveAll(f => f.Part == finding.Part).Add(finding)
    };
}

public sealed record Garage
{
    public bool Example { get; init; }
    public int? Year { get; init; }
    public BodyStyle Body { get; init; }
    public string Paint { get; init; } = "#5695CD";
    public RimDesign RimDesign { get; init; }
    public string Rims { get; init; } = "#BAC4D1";
    public ImmutableList<Repair> Repairs { get; init; } = [];
    public ImmutableList<string> Shopping { get; init; } = [];
    public ImmutableList<Inspection> Inspections { get; init; } = [];
    [JsonIgnore] public IEnumerable<Repair> Pending => Repairs.Where(r => r.EntryId is null);
    public decimal Estimate(int variant) => Pending.Sum(r => r.Price(variant)?.Total ?? 0);

    public Garage Put(Repair repair) => this with { Repairs = Repairs.RemoveAll(r => r.Id == repair.Id).Add(repair) };
    public Garage Put(Inspection inspection) => this with
    {
        Inspections = Inspections.RemoveAll(i => i.Id == inspection.Id).Add(inspection)
    };

    internal void Validate(Dictionary<Guid, JournalEntry> entries)
    {
        static bool Color(string? color) => color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);
        static void Check(bool valid)
        {
            if (!valid)
                throw new ArgumentException("Проверьте данные автомобиля, работ и осмотров.");
        }
        static void Note(string? comment, string? photo, ref int size)
        {
            Check(comment is { Length: <= 1000 });
            if (photo is null) return;
            size += photo.Length;
            Check(photo.Length <= 2_000_000 && photo.StartsWith("/9j/", StringComparison.Ordinal)
                && System.Buffers.Text.Base64.IsValid(photo));
            if (size > 32_000_000)
                throw new ArgumentException("В журнале уже 32 МБ фотографий. Удалите лишние снимки.");
        }

        if (Year < 1886 || Year > DateTime.Today.Year + 1)
            throw new ArgumentException("Проверьте год выпуска автомобиля.");
        if (!Color(Paint) || !Color(Rims))
            throw new ArgumentException("Укажите цвет в формате #RRGGBB.");
        if (Repairs is null || Inspections is null || Shopping is null)
            throw new ArgumentException("Неполные данные журнала.");
        Check(Enum.IsDefined(Body) && Enum.IsDefined(RimDesign) && Shopping.Distinct().Count() == Shopping.Count);
        foreach (var key in Shopping) Parts.Get(key);

        var ids = new HashSet<Guid>();
        var linked = new HashSet<Guid>();
        var size = 0;
        foreach (var repair in Repairs)
        {
            ArgumentNullException.ThrowIfNull(repair);
            Parts.Get(repair.Part);
            Check(repair.Id != Guid.Empty && ids.Add(repair.Id) && repair.Severity is >= 0 and <= 3);
            Check(repair.Date >= Journal.FirstDate && repair.Date <= DateOnly.FromDateTime(DateTime.Today));
            Journal.Text(repair.Method, 50, "Работа");
            Journal.Text(repair.Issue, 100, "Повреждение");
            Note(repair.Comment, repair.Photo, ref size);
            for (var i = 0; i < 3; i++) repair.Price(i)?.Validate();
            if (repair.EntryId is { } id)
                Check(linked.Add(id) && entries.TryGetValue(id, out var entry)
                    && entry.Category == JournalCategory.Repair && entry.Part == repair.Part && entry.Date >= repair.Date);
        }
        foreach (var inspection in Inspections)
        {
            ArgumentNullException.ThrowIfNull(inspection);
            ArgumentNullException.ThrowIfNull(inspection.Findings);
            Journal.Text(inspection.Car, 90, "Автомобиль");
            Check(inspection.Id != Guid.Empty && ids.Add(inspection.Id) && Enum.IsDefined(inspection.Body)
                && inspection.Date >= Journal.FirstDate && inspection.Date <= DateOnly.FromDateTime(DateTime.Today));
            var seen = new HashSet<string>();
            foreach (var finding in inspection.Findings)
            {
                ArgumentNullException.ThrowIfNull(finding);
                Parts.Get(finding.Part);
                Check(seen.Add(finding.Part) && finding.Microns is not (< 0 or > 99999));
                Journal.Text(finding.State, 120, "Состояние");
                if (finding.Cost is { } cost) Journal.ValidateAmount(cost);
                Note(finding.Comment, finding.Photo, ref size);
            }
        }
    }
}

public sealed partial class Journal
{
    public Journal WithGarage(Garage garage) => new(Car, Entries, Plans, garage);

    // Смета не влияет на статистику. Единственный источник фактической суммы — запись журнала.
    public Journal Finish(Guid id, DateOnly date, int odometer, decimal actual, bool replacement = false)
    {
        var repair = Garage.Pending.SingleOrDefault(r => r.Id == id)
            ?? throw new ArgumentException("Эта работа уже завершена или отсутствует.");
        if (date < repair.Date || date > DateOnly.FromDateTime(DateTime.Today))
            throw new ArgumentException("Дата ремонта должна быть между датой обнаружения и сегодняшним днём.");
        var method = replacement ? "Замена" : repair.Method;
        var entry = new JournalEntry(Guid.NewGuid(), date, odometer, JournalCategory.Repair,
            $"{method} · {Parts.Get(repair.Part).Name}", actual, repair.Part);
        var next = Garage.Put(repair with { EntryId = entry.Id, Method = method });
        return new Journal(Car, Entries.Append(entry), Plans, next with { Shopping = next.Shopping.Remove(repair.Part) });
    }
}
