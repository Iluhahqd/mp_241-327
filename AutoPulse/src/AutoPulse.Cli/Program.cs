using System.Globalization;
using System.Text;
using System.Text.Json;
using AutoPulse.Core;

Console.OutputEncoding = Encoding.UTF8;

try
{
    await ExecuteAsync(args);
    return 0;
}
catch (UsageException error)
{
    Console.Error.WriteLine(error.Message);
    Console.Error.WriteLine("Справка: autopulse --help");
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
{
    Console.Error.WriteLine($"Ошибка: {error.Message}");
    return 1;
}

static async Task ExecuteAsync(string[] args)
{
    if (args is [] or ["help"] or ["-h"] or ["--help"])
    {
        Console.WriteLine("""
            Автопульс — автожурнал с прогнозом обслуживания

            autopulse demo ФАЙЛ [--date YYYY-MM-DD]
            autopulse new ФАЙЛ --car "Марка Модель"
            autopulse show ФАЙЛ
            autopulse report ФАЙЛ [--date YYYY-MM-DD] [--days ДНИ]
            autopulse add ФАЙЛ --date YYYY-MM-DD --odo КМ --category КАТЕГОРИЯ --title "Описание" --amount РУБ
            autopulse plan ФАЙЛ --title "Работа" --date YYYY-MM-DD --odo КМ --budget РУБ [--days ДНИ] [--km КМ]
            autopulse forecast ФАЙЛ [--date YYYY-MM-DD] [--days ДНИ] [--pace calm|typical|busy]

            Категории: fuel, service, repair, insurance, other.
            Суммы: целое число или десятичная дробь с точкой. Горизонт по умолчанию 90 дней.
            """);
        return;
    }

    if (args.Length < 2)
        throw new UsageException("Укажите команду и путь к файлу журнала.");

    var path = args[1];
    var today = DateOnly.FromDateTime(DateTime.Today);
    switch (args[0])
    {
        case "new":
        {
            var options = Parse(args[2..], "car");
            await CreateAsync(path, Journal.Empty(Required(options, "car")));
            break;
        }
        case "demo":
        {
            var options = Parse(args[2..], "date");
            var date = options.TryGetValue("date", out var value) ? Date(value) : today;
            await CreateAsync(path, DemoJournal.Create(date));
            break;
        }
        case "show" when args.Length == 2:
        {
            var journal = await JournalFile.ReadAsync(path);
            Console.WriteLine(journal.Car);
            Console.WriteLine($"Записей: {journal.Entries.Count} · Дел в регламенте: {journal.Plans.Count}");
            foreach (var entry in journal.Entries.Reverse())
                Console.WriteLine($"{entry.Date:yyyy-MM-dd}  {Labels.Distance(entry.Odometer)}  {Labels.Category(entry.Category)}  {entry.Title}  {Labels.Money(entry.Amount)}");
            break;
        }
        case "add":
        {
            var options = Parse(args[2..], "date", "odo", "category", "title", "amount");
            var date = RecordedDate(Required(options, "date"), today);
            var categoryText = Required(options, "category");
            var category = categoryText.ToLowerInvariant() switch
            {
                "fuel" => JournalCategory.Fuel,
                "service" => JournalCategory.Service,
                "repair" => JournalCategory.Repair,
                "insurance" => JournalCategory.Insurance,
                "other" => JournalCategory.Other,
                _ => throw new UsageException("Используйте категорию fuel, service, repair, insurance или other.")
            };
            var journal = await JournalFile.ReadAsync(path);
            var entry = new JournalEntry(Guid.NewGuid(), date, Number(Required(options, "odo"), "odo"),
                category, Required(options, "title"), Amount(Required(options, "amount")));
            await JournalFile.WriteAsync(path, journal.Put(entry));
            Console.WriteLine($"Добавлена запись «{entry.Title}».");
            break;
        }
        case "plan":
        {
            var options = Parse(args[2..], "title", "date", "odo", "budget", "days", "km");
            var journal = await JournalFile.ReadAsync(path);
            var plan = new MaintenancePlan(Guid.NewGuid(), Required(options, "title"),
                RecordedDate(Required(options, "date"), today), Number(Required(options, "odo"), "odo"),
                OptionalNumber(options, "days"), OptionalNumber(options, "km"), Amount(Required(options, "budget")));
            await JournalFile.WriteAsync(path, journal.Put(plan));
            Console.WriteLine($"Добавлена работа «{plan.Title}».");
            break;
        }
        case "report":
        {
            var options = Parse(args[2..], "date", "days");
            var date = options.TryGetValue("date", out var value) ? Date(value) : today;
            var journal = await JournalFile.ReadAsync(path);
            var report = new ExpenseReport(journal, date, OptionalNumber(options, "days"));
            Console.WriteLine($"{journal.Car} · Расходы по {date:yyyy-MM-dd}");
            Console.WriteLine($"Всего: {Labels.Money(report.Total)}");
            if (report.CostPerKm is { } rate && report.Distance is { } distance)
                Console.WriteLine($"{Labels.Distance(distance)} · {Labels.Money(rate)} за км");
            else
                Console.WriteLine("Для расчёта цены километра нужны две записи с разным пробегом.");
            foreach (var category in report.Categories)
                Console.WriteLine($"{Labels.Category(category.Category)} · {category.Count} зап. · {Labels.Money(category.Amount)}");
            break;
        }
        case "forecast":
        {
            var options = Parse(args[2..], "date", "days", "pace");
            var date = options.TryGetValue("date", out var value) ? Date(value) : today;
            var days = OptionalNumber(options, "days") ?? 90;
            var pace = options.GetValueOrDefault("pace", "typical") switch
            {
                "calm" => DrivingPace.Calm,
                "typical" => DrivingPace.Typical,
                "busy" => DrivingPace.Busy,
                _ => throw new UsageException("Для --pace используйте calm, typical или busy.")
            };
            var journal = await JournalFile.ReadAsync(path);
            ShowForecast(journal, date, days, pace);
            break;
        }
        default:
            throw new UsageException($"Неизвестная команда или лишние параметры: {args[0]}.");
    }
}

static void ShowForecast(Journal journal, DateOnly date, int days, DrivingPace pace)
{
    var forecast = new MaintenanceForecast().Calculate(journal, date, days, pace);
    Console.WriteLine($"{journal.Car}  ·  Прогноз до {forecast.Through:yyyy-MM-dd}");
    Console.WriteLine($"Резерв на обслуживание: {Labels.Money(forecast.Reserve)}");
    Console.WriteLine(forecast.ScenarioKmPerDay is { } rate
        ? $"Темп поездок: {Labels.Rate(rate)}"
        : "Темп поездок: нужны показания за разные даты");
    foreach (var item in forecast.Items)
    {
        var due = item.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "без даты";
        var range = item.Date < date ? "срок прошёл" :
            item.IsWithin(forecast.Through) ? "в резерве" :
            item.Date is not null ? "за горизонтом" : "без оценки";
        Console.WriteLine($"{due,-10}  {item.Plan.Title}  {Labels.Money(item.Plan.Budget)}  {Labels.Reason(item.Reason)}  ({range})");
    }
}

static async Task CreateAsync(string path, Journal journal)
{
    if (File.Exists(path))
        throw new UsageException("Файл уже существует. Укажите новый путь.");

    await JournalFile.WriteAsync(path, journal);
    Console.WriteLine(Path.GetFullPath(path));
}

static Dictionary<string, string> Parse(string[] args, params string[] allowed)
{
    var result = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var index = 0; index < args.Length; index += 2)
    {
        var flag = args[index];
        if (!flag.StartsWith("--", StringComparison.Ordinal) || !allowed.Contains(flag[2..]))
            throw new UsageException($"Неизвестный параметр: {flag}.");
        if (index + 1 == args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new UsageException($"Укажите значение для {flag}.");
        if (!result.TryAdd(flag[2..], args[index + 1]))
            throw new UsageException($"Параметр {flag} указывается один раз.");
    }
    return result;
}

static string Required(Dictionary<string, string> values, string name) =>
    values.TryGetValue(name, out var value) ? value : throw new UsageException($"Укажите --{name}.");

static DateOnly Date(string value) => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
    DateTimeStyles.None, out var date) && date >= Journal.FirstDate
        ? date : throw new UsageException("Введите дату в формате YYYY-MM-DD, начиная с 1900 года.");

static DateOnly RecordedDate(string value, DateOnly today)
{
    var date = Date(value);
    return date <= today ? date : throw new UsageException("Дата выполненной работы или поездки не может быть в будущем.");
}

static int? OptionalNumber(Dictionary<string, string> values, string name) =>
    values.TryGetValue(name, out var value) ? Number(value, name) : null;

static int Number(string value, string name) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
    ? number : throw new UsageException($"Введите целое неотрицательное число для --{name}.");

static decimal Amount(string value) => decimal.TryParse(value, NumberStyles.AllowDecimalPoint,
    CultureInfo.InvariantCulture, out var amount)
        ? amount : throw new UsageException("Укажите сумму в рублях. Десятичный разделитель — точка.");

sealed class UsageException(string message) : Exception(message);
