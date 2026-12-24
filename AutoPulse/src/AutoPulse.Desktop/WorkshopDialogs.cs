using AutoPulse.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using SkiaSharp;

namespace AutoPulse.Desktop;

internal static partial class JournalDialogs
{
    internal static readonly string[] Bodies = ["Tesla Model 3", "Honda e", "Toyota Land Cruiser 200"];
    internal static readonly string[] Variants = ["Эконом", "Стандарт", "Максимум"];
    internal static readonly string[] Severity = ["Без повреждения", "Лёгкое", "Среднее", "Сильное"];
    internal static readonly string[] States = ["Заводское покрытие", "Повторная покраска", "Следы кузовного ремонта",
        "Вмятина", "Коррозия", "Деталь заменена"];
    private static readonly string[] Issues = ["Царапина", "Скол", "Вмятина", "Коррозия", "Трещина",
        "Деформация", "Отсутствующая деталь", "Свой вариант"];
    private static readonly string[] Methods = ["Полировка", "Локальная покраска", "Полная покраска", "Рихтовка",
        "Ремонт", "Замена на новую деталь", "Замена на б/у деталь"];

    internal static ComboBox Choice(string[] items, int index = 0) => new()
    {
        ItemsSource = items, SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch
    };

    internal static ComboBox PartChoice(string? part) =>
        Choice(["Без привязки", .. Parts.All.Select(p => p.Name)], Array.FindIndex(Parts.All, p => p.Key == part) + 1);

    private static string? PartKey(ComboBox part) => part.SelectedIndex > 0 ? Parts.All[part.SelectedIndex - 1].Key : null;
    private static string Price(decimal? cost) => cost?.ToString(Invariant) ?? "";

    public static Task<Journal?> DamageAsync(Window owner, Journal journal, string key, Repair? existing = null)
    {
        var index = existing is null ? 0 : Array.IndexOf(Issues, existing.Issue);
        var issue = Choice(Issues, index < 0 ? Issues.Length - 1 : index);
        var custom = Field("Свой вариант", index < 0 ? existing!.Issue : "", "Укажите повреждение");
        custom.IsEnabled = index < 0;
        issue.SelectionChanged += (_, _) => custom.IsEnabled = issue.SelectedIndex == Issues.Length - 1;
        var severity = Choice(Severity[1..], (existing?.Severity ?? 1) - 1);
        var method = Choice(Methods, Math.Max(0, Array.IndexOf(Methods, existing?.Method ?? Methods[0])));
        var today = DateOnly.FromDateTime(DateTime.Today);
        var date = Field("Дата", FormatDate(existing?.Date ?? today), "ДД.ММ.ГГГГ");
        var note = Field("Комментарий", existing?.Comment ?? "", "Где и что заметили");
        var photo = new PhotoPicker(existing?.Photo);
        return ShowFormAsync(owner, Parts.Get(key).Name,
            [("Повреждение", issue), ("Свой вариант", custom), ("Степень", severity), ("Дата обнаружения", date),
             ("Восстановление", method), ("Комментарий", note), ("Снимок", photo)], () =>
            {
                var repair = existing ?? new Repair(Guid.NewGuid(), key, today, "", 1, "");
                return journal.WithGarage(journal.Garage.Put(repair with
                {
                    Date = ReadDate(date, today), Issue = custom.IsEnabled ? Value(custom) : Issues[issue.SelectedIndex],
                    Method = Methods[method.SelectedIndex], Severity = severity.SelectedIndex + 1,
                    Comment = Value(note), Photo = photo.Data
                }));
            });
    }

    public static Task<Journal?> QuoteAsync(Window owner, Journal journal, Repair repair, int variant)
    {
        var old = repair.Price(variant);
        var parts = Field("Детали", Price(old?.Parts), "₽");
        var work = Field("Работа", Price(old?.Labour), "₽");
        var materials = Field("Материалы", Price(old?.Materials), "₽");
        var extra = Field("Прочие", Price(old?.Extra), "₽");
        var discount = Field("Скидка", Price(old?.Discount), "₽");
        TextBox[] fields = [parts, work, materials, extra, discount];
        var total = Heading("");
        decimal Cost(TextBox field) => Value(field) == "" ? 0 : ReadAmount(field);
        Quote? Read() => fields.All(f => Value(f) == "") ? null :
            new Quote(Cost(parts), Cost(work), Cost(materials), Cost(extra), Cost(discount));
        void Update()
        {
            try { total.Text = Read() is { } q ? Labels.Money(q.Total) : "Цена не указана"; }
            catch (ArgumentException) { total.Text = "Проверьте суммы"; }
        }
        foreach (var field in fields) field.TextChanged += (_, _) => Update();
        Update();
        return ShowFormAsync(owner, Variants[variant] + " · " + Parts.Get(repair.Part).Name,
            [("Детали, ₽", parts), ("Работа, ₽", work), ("Материалы, ₽", materials), ("Дополнительно, ₽", extra),
             ("Скидка, ₽", discount), ("Итого", total)],
            () => journal.WithGarage(journal.Garage.Put(repair.WithPrice(variant, Read()))));
    }

    public static Task<Journal?> FinishAsync(Window owner, Journal journal, Repair repair, bool replacement)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var date = Field("Дата", FormatDate(today), "ДД.ММ.ГГГГ");
        var odo = Field("Пробег", Number(journal.Entries.LastOrDefault()?.Odometer), "Километры");
        var actual = Field("Оплачено", "", "Укажите фактическую сумму");
        return ShowFormAsync(owner, (replacement ? "Замена" : "Завершить") + " · " + Parts.Get(repair.Part).Name,
            [("Дата", date), ("Пробег, км", odo), ("Оплачено, ₽", actual)],
            () => journal.Finish(repair.Id, ReadDate(date, today), ReadInteger(odo, "Пробег"), ReadAmount(actual), replacement));
    }

    public static Task<Journal?> NewInspectionAsync(Window owner, Journal journal)
    {
        var car = Field("Автомобиль", "", "Марка, модель, год или VIN");
        var body = Choice(Bodies);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var date = Field("Дата", FormatDate(today), "ДД.ММ.ГГГГ");
        return ShowFormAsync(owner, "Осмотр перед покупкой", [("Автомобиль", car), ("3D-модель", body), ("Дата", date)],
            () => journal.WithGarage(journal.Garage.Put(new Inspection(Guid.NewGuid(), Value(car), ReadDate(date, today),
                (BodyStyle)body.SelectedIndex, []))));
    }

    public static Task<Journal?> FindingAsync(Window owner, Journal journal, Inspection report, string key)
    {
        var old = report.Findings.FirstOrDefault(f => f.Part == key);
        var flags = new WrapPanel();
        var checks = States.Select(state => new CheckBox
        {
            Content = state, IsChecked = old?.State.Split(", ").Contains(state) == true,
            Margin = new Thickness(0, 0, 9, 0)
        }).ToArray();
        foreach (var check in checks) flags.Children.Add(check);
        var thickness = Field("Толщина", Number(old?.Microns), "Необязательно");
        var cost = Field("Смета", Price(old?.Cost), "Необязательно");
        var note = Field("Комментарий", old?.Comment ?? "", "Наблюдения");
        var photo = new PhotoPicker(old?.Photo);
        return ShowFormAsync(owner, Parts.Get(key).Name,
            [("Состояние", flags), ("Толщина, мкм", thickness), ("Комментарий", note), ("Снимок", photo),
             ("Оценка ремонта, ₽", cost), ("Автомобиль", Paragraph(report.Car)), ("Дата", Paragraph(Labels.Date(report.Date)))], () =>
            {
                var state = string.Join(", ", checks.Where(b => b.IsChecked == true).Select(b => b.Content));
                if (state.Length == 0) throw new ArgumentException("Отметьте состояние детали.");
                if (checks[0].IsChecked == true && checks[1].IsChecked == true)
                    throw new ArgumentException("Выберите один тип покрытия.");
                var finding = new Finding(key, state, ReadOptional(thickness, "Толщина"), Value(note),
                    Value(cost) == "" ? null : ReadAmount(cost), photo.Data);
                return journal.WithGarage(journal.Garage.Put(report.Put(finding)));
            });
    }

    private sealed class PhotoPicker : StackPanel
    {
        public string? Data { get; private set; }

        public PhotoPicker(string? data)
        {
            Data = data;
            Orientation = Orientation.Horizontal;
            var add = new Button { Content = Data == null ? "Прикрепить" : "Заменить" };
            var remove = new Button { Content = "Убрать", IsVisible = Data != null, Classes = { "flat" } };
            Children.Add(add);
            Children.Add(remove);
            remove.Click += (_, _) =>
            {
                Data = null;
                add.Content = "Прикрепить";
                remove.IsVisible = false;
            };
            add.Click += async (_, _) =>
            {
                if (this.GetVisualRoot() is not Window owner) return;
                try
                {
                    var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = "Снимок детали", FileTypeFilter = [FilePickerFileTypes.ImageAll]
                    });
                    if (files.Count == 0) return;
                    await using var stream = await files[0].OpenReadAsync();
                    using var codec = SKCodec.Create(stream);
                    if (codec is null || (long)codec.Info.Width * codec.Info.Height > 40_000_000)
                        throw new InvalidDataException("Выберите изображение до 40 Мп.");
                    var info = codec.Info;
                    using var original = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Снимок не читается.");
                    double scale = Math.Min(1, 1200.0 / Math.Max(info.Width, info.Height));
                    using var resized = original.Resize(new SKImageInfo(Math.Max(1, (int)(info.Width * scale)),
                        Math.Max(1, (int)(info.Height * scale))), SKFilterQuality.High);
                    using var jpeg = resized?.Encode(SKEncodedImageFormat.Jpeg, 84)
                        ?? throw new InvalidDataException("Не удалось уменьшить снимок.");
                    Data = Convert.ToBase64String(jpeg.ToArray());
                    add.Content = "Заменить";
                    remove.IsVisible = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                {
                    await ShowMessageAsync(owner, "Не удалось открыть фото", ex.Message);
                }
            };
        }
    }
}
