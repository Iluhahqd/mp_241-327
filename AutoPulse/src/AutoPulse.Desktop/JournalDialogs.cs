using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AutoPulse.Core;

namespace AutoPulse.Desktop;

internal enum SaveDecision { Cancel, Discard, Save }

internal static partial class JournalDialogs
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static Task<Journal?> EditCarAsync(Window owner, Journal? journal)
    {
        var name = Field("Автомобиль", journal?.Car ?? "", "Например, Kia Rio");
        var garage = journal?.Garage ?? new Garage();
        var year = Field("Год", Number(garage.Year), "Необязательно");
        var body = Choice(Bodies, (int)garage.Body);
        var paint = Field("Кузов", garage.Paint, "#RRGGBB");
        var rims = Field("Диски", garage.Rims, "#RRGGBB");
        return ShowFormAsync(owner, journal is null ? "Новый автожурнал" : "Настроить авто",
            [("Марка и модель", name), ("Год выпуска", year), ("3D-модель", body), ("Кузов · HEX", paint), ("Диски · HEX", rims)],
            () => (journal ?? Journal.Empty(Value(name))).WithCar(Value(name)).WithGarage(garage with
            {
                Year = ReadOptional(year, "Год выпуска"), Body = (BodyStyle)body.SelectedIndex,
                Paint = Value(paint), Rims = Value(rims)
            }));
    }

    public static Task<Journal?> EditEntryAsync(Window owner, Journal journal, DateOnly today,
        JournalEntry? original = null, MaintenancePlan? complete = null)
    {
        var title = Field("Описание", original?.Title ?? complete?.Title ?? "", "Например, заправка АИ-95");
        var date = Field("Дата", FormatDate(original?.Date ?? today), "ДД.ММ.ГГГГ");
        var lastReading = journal.Entries.LastOrDefault()?.Odometer;
        if (complete is not null)
            lastReading = Math.Max(lastReading ?? 0, complete.LastOdometer);
        var odo = Field("Пробег", Number(original?.Odometer ?? lastReading), "Километры");
        var money = Field("Сумма", (original?.Amount ?? complete?.Budget ?? 0).ToString(Invariant), "Рубли");
        var category = new ComboBox
        {
            ItemsSource = Enum.GetValues<JournalCategory>().Select(Labels.Category).ToArray(),
            SelectedIndex = (int)(original?.Category ?? (complete is null ? JournalCategory.Fuel : JournalCategory.Service)),
            IsEnabled = complete is null && (original is null || !journal.Plans.Any(plan => plan.LastEntryId == original.Id)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(category, "Категория");

        var part = PartChoice(original?.Part ?? complete?.Part);
        if (original is not null && journal.Garage.Repairs.Any(r => r.EntryId == original.Id))
            category.IsEnabled = part.IsEnabled = false;
        var heading = complete is not null ? "Завершить работу" : original is null ? "Новая запись" : "Изменить запись";
        return ShowFormAsync(owner, heading,
            [("Описание", title), ("Категория", category), ("Деталь", part), ("Дата, ДД.ММ.ГГГГ", date), ("Пробег, км", odo), ("Сумма, ₽", money)],
            () =>
            {
                var entry = new JournalEntry(original?.Id ?? Guid.NewGuid(), ReadDate(date, today),
                    ReadInteger(odo, "Пробег"), (JournalCategory)category.SelectedIndex, Value(title).Trim(), ReadAmount(money), PartKey(part));
                return complete is null ? journal.Put(entry) : journal.Complete(complete.Id, entry);
            });
    }

    public static Task<Journal?> EditPlanAsync(Window owner, Journal journal, DateOnly today, MaintenancePlan? original = null)
    {
        var title = Field("Работа", original?.Title ?? "", "Например, замена масла");
        var date = Field("Дата последнего выполнения", FormatDate(original?.LastDate ?? today), "ДД.ММ.ГГГГ");
        var odo = Field("Пробег последнего выполнения",
            Number(original?.LastOdometer ?? journal.Entries.LastOrDefault()?.Odometer), "Километры");
        var days = Field("Интервал в днях", Number(original?.IntervalDays), "Необязательно");
        var km = Field("Интервал в километрах", Number(original?.IntervalKm), "Необязательно");
        var money = Field("Бюджет", (original?.Budget ?? 0).ToString(Invariant), "Рубли");

        var part = PartChoice(original?.Part);
        return ShowFormAsync(owner, original is null ? "Новая работа" : "Изменить работу",
            [("Работа", title), ("Деталь", part), ("Последняя дата", date), ("Пробег тогда, км", odo),
             ("Интервал, дней", days), ("Интервал, км", km), ("Бюджет, ₽", money)],
            () =>
            {
                var recorded = ReadDate(date, today);
                var odometer = ReadInteger(odo, "Пробег");
                var linkedEntry = original?.LastDate == recorded && original.LastOdometer == odometer
                    ? original.LastEntryId : null;
                return journal.Put(new MaintenancePlan(original?.Id ?? Guid.NewGuid(), Value(title).Trim(), recorded,
                    odometer, ReadOptional(days, "Интервал в днях"), ReadOptional(km, "Интервал в км"),
                    ReadAmount(money), linkedEntry, PartKey(part)));
            });
    }

    public static Task<SaveDecision> AskSaveAsync(Window owner)
    {
        var window = Create("Сохранить изменения?", 510);
        var cancel = Action("Отмена", () => window.Close(SaveDecision.Cancel));
        var discard = Action("Не сохранять", () => window.Close(SaveDecision.Discard));
        var save = Action("Сохранить", () => window.Close(SaveDecision.Save), primary: true);
        window.Content = new StackPanel
        {
            Spacing = 14,
            Children = { Heading("Сохранить изменения?"), Paragraph("В журнале есть несохранённые изменения."), Buttons(cancel, discard, save) }
        };
        return window.ShowDialog<SaveDecision>(owner);
    }

    public static Task<bool> ConfirmDeleteAsync(Window owner, string title)
    {
        var window = Create("Подтверждение удаления", 510);
        var cancel = Action("Отмена", () => window.Close(false));
        var remove = Action("Удалить", () => window.Close(true), primary: true);
        window.Content = new StackPanel
        {
            Spacing = 14,
            Children = { Heading("Подтверждение удаления"), Paragraph($"Удалить «{title}» из текущего журнала?"), Buttons(cancel, remove) }
        };
        return window.ShowDialog<bool>(owner);
    }

    public static Task ShowMessageAsync(Window owner, string title, string text)
    {
        var window = Create(title, 545);
        var content = new ScrollViewer { MaxHeight = 350, Content = Paragraph(text) };
        window.Content = new StackPanel
        {
            Spacing = 14,
            Children = { Heading(title), content, Buttons(Action("Закрыть", () => window.Close(), primary: true)) }
        };
        return window.ShowDialog(owner);
    }

    public static Task ShowHelpAsync(Window owner)
    {
        var window = Create("Справка Автопульса", 635);
        var modifier = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl";
        var cli = new TextBox
        {
            FontFamily = FontFamily.Parse("monospace"),
            AcceptsReturn = true, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            Text = """
                autopulse demo demo.autopulse.json
                autopulse report demo.autopulse.json --days 30
                autopulse forecast demo.autopulse.json --days 90 --pace calm
                autopulse --help
                """
        };
        var guide = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Heading("Начало работы"),
                Paragraph("Выберите «Новый» и назовите автомобиль. Через «+ Запись» внесите расходы с пробегом. Для отдельного показания одометра укажите сумму 0 ₽. В разделе «Расходы» нажмите на категорию, чтобы увидеть её записи."),
                Heading("Гараж и детали"),
                Paragraph("Тяните мышью, чтобы вращать машину. Колесо меняет масштаб, правая кнопка или Shift и перетаскивание сдвигают камеру. F11 открывает студию во весь экран, Esc возвращает в окно. Сброс закрывает панели и возвращает камеру."),
                Paragraph("Выберите деталь на модели или в списке. В карточке можно открыть дверь, капот или багажник, найти запчасть и отметить повреждение. Обводка показывает границы детали под курсором. Сменить 3D-модель можно над машиной. Для поиска используются марка, модель и год из журнала. Настройте их в гараже."),
                Heading("Ремонт и осмотры"),
                Paragraph("На каждое повреждение создаётся работа. Сравните цены в разделе «Ремонт». В расходы попадёт только фактическая сумма после завершения. Удаление связанной записи вернёт работу в смету. Снимки сохраняются в JSON вместе с журналом."),
                Paragraph("В «Осмотрах» создайте отдельную машину, выберите участок и внесите результат замера. Смета осмотра не меняет расходы вашей машины. PDF можно получить в разделе отчёта. Опрос «Можно ли ехать?» проходите только на безопасной стоянке. Он не заменяет диагностику."),
                Heading("Как читать прогноз"),
                Paragraph("Темп по журналу — разница пробега между первой и последней датами в пределах 90 дней от последней записи. Сценарии меняют будущий темп на −40% или +40%. Дату с пометкой «по пробегу» считайте оценкой."),
                Paragraph("В резерв входит ближайшее выполнение каждой работы, срок которой попадает в выбранный горизонт, включая работы с прошедшим сроком. Чтобы перенести следующую дату, отметьте работу выполненной в регламенте."),
                Heading("Горячие клавиши"),
                Paragraph($"F1 — справка\n{modifier}+N — новый журнал\n{modifier}+O — открыть\n{modifier}+S — сохранить\n{modifier}+Shift+S — сохранить как\n{modifier}+E — новая запись"),
                Heading("Авторы 3D-моделей"),
                Paragraph("Toyota Land Cruiser 200 — THNMOOB и 506609. Tesla Model 3 — Ameer Studio. Honda e — Xlay3D. Модели адаптированы для гаража по CC BY 4.0. Ссылки на оригиналы и описание изменений есть в AutoPulse/MODELS.md."),
                Heading("Командная строка"),
                cli,
                Paragraph("Из репозитория используйте dotnet run --project src/AutoPulse.Cli -- перед параметрами команды."),
                Buttons(Action("Закрыть", () => window.Close(), primary: true))
            }
        };
        window.Content = new ScrollViewer { Content = guide, MaxHeight = 510 };
        return window.ShowDialog(owner);
    }

    private static Task<Journal?> ShowFormAsync(Window owner, string title,
        (string Label, Control Field)[] fields, Func<Journal> submit)
    {
        var window = Create(title, 530);
        var panel = new StackPanel { Spacing = 9, Children = { Heading(title) } };
        foreach (var (label, field) in fields)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("153,*"), ColumnSpacing = 10 };
            grid.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } });
            Grid.SetColumn(field, 1);
            grid.Children.Add(field);
            panel.Children.Add(grid);
        }

        if (fields.Any(item => item.Label == "Интервал, дней"))
            panel.Children.Add(Paragraph("Заполните хотя бы один интервал. Если заданы оба, учитывается ближайший срок."));
        var error = Paragraph("");
        error.Classes.Add("overdue");
        error.IsVisible = false;
        panel.Children.Add(error);
        var save = Action("Сохранить", () =>
        {
            try
            {
                window.Close(submit());
            }
            catch (ArgumentException exception)
            {
                error.Text = exception.Message;
                error.IsVisible = true;
            }
        }, primary: true);
        save.IsDefault = true;
        panel.Children.Add(Buttons(Action("Отмена", () => window.Close()), save));
        window.Content = fields.Length > 6
            ? new ScrollViewer { Content = panel, MaxHeight = Math.Min(650, Math.Max(400, owner.Bounds.Height - 115)) }
            : panel;
        return window.ShowDialog<Journal?>(owner);
    }

    private static Window Create(string title, double width)
    {
        var window = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Padding = new Thickness(20)
        };
        window.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
                window.Close();
        };
        return window;
    }

    private static Button Action(string title, Action execute, bool primary = false)
    {
        var button = new Button { Content = title };
        button.Classes.Add(primary ? "primary" : "flat");
        button.Click += (_, _) => execute();
        return button;
    }

    private static StackPanel Buttons(params Button[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 6 };
        foreach (var button in buttons)
            panel.Children.Add(button);

        return panel;
    }

    private static TextBox Field(string name, string text, string placeholder)
    {
        var field = new TextBox { Text = text, Watermark = placeholder };
        field.GotFocus += (_, _) => field.SelectAll();
        AutomationProperties.SetName(field, name);
        return field;
    }

    private static TextBlock Heading(string text) => new() { Text = text, Classes = { "section" } };
    private static TextBlock Paragraph(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    private static string Value(TextBox field) => field.Text?.Trim() ?? "";
    private static string FormatDate(DateOnly date) => date.ToString("dd.MM.yyyy", Invariant);
    private static string Number(int? number) => number?.ToString(Invariant) ?? "";

    private static DateOnly ReadDate(TextBox field, DateOnly today) =>
        DateOnly.TryParseExact(Value(field), ["dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd"], Invariant, DateTimeStyles.None, out var date)
        && date >= Journal.FirstDate && date <= today
            ? date : throw new ArgumentException("Укажите дату ДД.ММ.ГГГГ, начиная с 1900 года. Дата не может быть в будущем.");

    private static int ReadInteger(TextBox field, string name) =>
        int.TryParse(Value(field), NumberStyles.None, Invariant, out var number)
            ? number : throw new ArgumentException($"Поле «{name}» принимает целое неотрицательное число.");

    private static int? ReadOptional(TextBox field, string name) => Value(field).Length == 0 ? null : ReadInteger(field, name);

    private static decimal ReadAmount(TextBox field) =>
        decimal.TryParse(Value(field).Replace(',', '.'), NumberStyles.AllowDecimalPoint, Invariant, out var value)
            ? value : throw new ArgumentException("Укажите сумму числом, например 1500,50.");
}
