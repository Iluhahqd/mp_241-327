using System.ComponentModel;
using System.Diagnostics;
using AutoPulse.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using static AutoPulse.Desktop.JournalDialogs;

namespace AutoPulse.Desktop;

public partial class MainWindow
{
    private async Task ApplyAsync(Task<Journal?> edit)
    {
        if (await edit is { } changed)
        {
            _session.Change(changed);
            Status.Text = "Изменения внесены в журнал. Сохраните файл, чтобы продолжить позже.";
        }
    }

    private async void Browse(Uri uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            await ShowMessageAsync(this, "Не удалось открыть браузер", ex.Message + "\n" + uri);
        }
    }

    private void RenderDrawer(Journal journal)
    {
        var garage = journal.Garage;
        var panel = PartContent.Children;
        panel.Clear();
        PartDrawer.Offset = default;
        PartDrawer.IsVisible = _part != null || _mode is Mode.Body or Mode.Cabin || Inspection != null;
        if (!PartDrawer.IsVisible) return;
        if (_part is not { } key)
        {
            panel.Add(Heading(Inspection is null ? "Каталог деталей" : "Карта осмотра"));
            panel.Add(Text("Выберите на модели или в списке", "muted", 12));
            foreach (var part in Parts.All.Where(p => Scene.HasPart(p.Key) && (_mode != Mode.Cabin || p.InCabin)))
                panel.Add(Link(part.Name, () => PickPart(part.Key), "navigation"));
            return;
        }

        var item = Parts.Get(key);
        panel.Add(Columns("*,Auto", Heading(item.Name), Link("Закрыть", () => PickPart(null))));
        panel.Add(Text(item.Location, "accentText"));
        panel.Add(Text(item.Purpose, "muted"));
        if (!Scene.HasPart(key)) panel.Add(Text("На этой модели деталь нельзя выделить отдельно.", "muted"));
        string hinge = key.StartsWith("handle", StringComparison.Ordinal) ? "door" + key[^2..] : key;
        if (hinge.StartsWith("door", StringComparison.Ordinal) || hinge is "hood" or "trunk")
        {
            panel.Add(Link(Scene.Opened(hinge) ? "Закрыть деталь" : "Открыть деталь", () =>
            {
                Scene.Toggle(hinge);
                RenderDrawer(_session.Current);
            }, "selected"));
        }

        if (Inspection is { } inspection)
        {
            if (inspection.Findings.FirstOrDefault(f => f.Part == key) is { } finding)
            {
                panel.Add(Heading(finding.State));
                panel.Add(Text(FindingDetails(finding), "muted"));
                AddPhoto(PartContent, finding.Photo);
            }
            else panel.Add(Text("Ещё не осмотрено", "muted"));
            panel.Add(Link("Записать осмотр", async () => await ApplyAsync(FindingAsync(this, journal, inspection, key)), "primary"));
            return;
        }

        var pending = garage.Pending.Where(r => r.Part == key).ToArray();
        var history = journal.Entries.Where(e => e.Part == key).Reverse().ToArray();
        var latest = garage.Repairs.Where(r => r.Part == key && r.EntryId != null)
            .OrderByDescending(r => journal.Entries.Single(e => e.Id == r.EntryId).Date).FirstOrDefault();
        var state = pending.Any(r => r.Severity > 0) ? "Есть повреждения" : latest != null
            ? (latest.Method.StartsWith("Замена", StringComparison.Ordinal) ? "Заменено" : "Восстановлено")
            : "Нет отметок о повреждении";
        panel.Add(Text(state, pending.Any(r => r.Severity > 0) ? "overdue" : "accentText"));
        foreach (var r in pending)
        {
            panel.Add(Text($"{r.Issue} · {Severity[r.Severity]}\n{Labels.Date(r.Date)} · {r.Method}\n{r.Comment}".Trim(), ""));
            AddPhoto(PartContent, r.Photo);
            if (r.Severity > 0)
                panel.Add(Link("Изменить отметку", async () => await ApplyAsync(DamageAsync(this, journal, key, r))));
            panel.Add(Link("Найти услугу", () => Browse(Parts.Search(journal, key, 3, r.Method))));
        }
        var forecasts = _planner.Calculate(journal, Today, _preferences.Days, _preferences.Pace);
        foreach (var f in forecasts.Items.Where(f => f.Plan.Part == key))
            panel.Add(Text($"{f.Plan.Title} · {(f.Date is { } d ? Labels.Date(d) : "Нет даты")} · {Labels.Money(f.Plan.Budget)}", "accentText"));
        var shop = Choice(["Авито", "Ozon", "Яндекс Маркет", "Яндекс Поиск"]);
        panel.Add(shop);
        panel.Add(Link("Найти запчасть", () => Browse(Parts.Search(journal, key, shop.SelectedIndex)), "primary"));
        bool listed = garage.Shopping.Contains(key);
        panel.Add(Link(listed ? "Убрать из покупок" : "Добавить в покупки", () =>
        {
            var shopping = listed ? garage.Shopping.Remove(key) : garage.Shopping.Add(key);
            _session.Change(journal.WithGarage(garage with { Shopping = shopping }));
        }, "navigation"));
        panel.Add(Link("Отметить повреждение", async () => await ApplyAsync(DamageAsync(this, journal, key)), "navigation"));
        var manual = new Repair(Guid.NewGuid(), key, Today, "Плановая работа", 0, "Ремонт");
        panel.Add(Link(pending.Length == 0 ? "Добавить в смету" : "К смете", () =>
        {
            if (pending.Length == 0) _session.Change(journal.WithGarage(garage.Put(manual)));
            SwitchPage(Page.Workshop);
        }, "navigation"));
        if (pending.Length <= 1)
            panel.Add(Link("Отметить замену", async () => await ApplyAsync(FinishAsync(this,
                pending.Length == 0 ? journal.WithGarage(garage.Put(manual)) : journal, pending.FirstOrDefault() ?? manual, true)), "navigation"));
        else
            panel.Add(Link("Выбрать работу для замены", () => SwitchPage(Page.Workshop), "navigation"));
        panel.Add(Heading("История"));
        string Describe(JournalEntry entry) => $"{Labels.Date(entry.Date)} · {entry.Title} · {Labels.Money(entry.Amount)}";
        panel.Add(Text(history.Length == 0 ? "Записей о работах пока нет" : Describe(history[0]), "muted"));
        if (history.Length > 0)
            panel.Add(Link("Посмотреть историю", async () => await ShowMessageAsync(this, item.Name,
                string.Join("\n\n", history.Select(Describe))), "selected"));
        foreach (var old in garage.Repairs.Where(r => r.Part == key && r.EntryId != null && r.Photo != null))
        {
            panel.Add(Text($"До ремонта · {Labels.Date(old.Date)}", "muted"));
            AddPhoto(PartContent, old.Photo);
        }
    }

    private static void AddPhoto(StackPanel panel, string? data)
    {
        if (data is null) return;
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(data));
            using var codec = SkiaSharp.SKCodec.Create(stream);
            if (codec is null || (long)codec.Info.Width * codec.Info.Height > 2_000_000)
                throw new InvalidDataException();
            using var input = new MemoryStream(Convert.FromBase64String(data));
            var bitmap = Bitmap.DecodeToWidth(input, 480);
            var image = new Image { Source = bitmap, MaxHeight = 198, Stretch = Stretch.Uniform };
            image.DetachedFromVisualTree += (_, _) => bitmap.Dispose();
            panel.Children.Add(image);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or FormatException or InvalidOperationException)
        {
            panel.Children.Add(Text("Снимок повреждён", "overdue"));
        }
    }

    private void OpenPart(string key)
    {
        ClearStudio();
        SwitchPage(Page.Home);
        PickPart(key);
    }

    private void RenderWorkshop(Journal journal)
    {
        var garage = journal.Garage;
        var rows = ToolsPage.Children;
        rows.Clear();
        var jobs = garage.Pending.OrderByDescending(r => r.Date).ToArray();
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (jobs.Length > 0) tools.Children.Add(Link("Смета в PDF", () => Export(null), "selected"));
        tools.Children.Add(Link("Добавить работу", () =>
        {
            ClearStudio();
            SwitchPage(Page.Home);
            SetMode(Mode.Body);
        }, "primary"));
        rows.Add(Columns("*,Auto", TitleText("Ремонт"), tools));
        rows.Add(Text("Предварительные суммы по введённым ценам. Нажмите на вариант работы, чтобы указать цены и скидку.", "muted", 14));

        var totals = new List<Control>();
        for (int i = 0; i < 3; i++)
        {
            int count = jobs.Count(r => r.Price(i) != null);
            totals.Add(new StackPanel { Spacing = 3, Children =
            {
                Text(Variants[i], "muted"), Heading(count == 0 ? "Нет цен" : Labels.Money(garage.Estimate(i))),
                Text($"Оценено работ · {count} из {jobs.Length}", count < jobs.Length ? "overdue" : "muted", 12)
            } });
        }
        rows.Add(Section(Columns("*,*,*", totals.ToArray())));
        if (jobs.Length == 0)
            rows.Add(Empty("Открытых работ нет. Выберите деталь в гараже и отметьте повреждение или добавьте её в смету."));
        foreach (var job in jobs)
        {
            var work = new StackPanel { Spacing = 7 };
            var part = Parts.Get(job.Part);
            work.Children.Add(Columns("*,Auto", Heading(part.Name), Link("На модели", () => OpenPart(job.Part))));
            work.Children.Add(Text($"{job.Issue}   /   {job.Method}   /   {Labels.Date(job.Date)}", "muted"));
            var options = Enumerable.Range(0, 3).Select(i =>
            {
                var price = job.Price(i);
                var label = price != null ? Labels.Money(price.Total) : "Ввести цену";
                var button = Link(Variants[i], async () => await ApplyAsync(QuoteAsync(this, journal, job, i)), "navigation");
                button.Content = Detail(Variants[i], label);
                return button;
            }).ToArray();
            work.Children.Add(Columns("*,*,*", options));
            work.Children.Add(new WrapPanel { Children =
            {
                Link("Завершить", async () => await ApplyAsync(FinishAsync(this, journal, job, false)), "primary"),
                Link("Отметить замену", async () => await ApplyAsync(FinishAsync(this, journal, job, true))),
                Link("Найти услугу", () => Browse(Parts.Search(journal, job.Part, 3, job.Method))),
                Link("Удалить", async () =>
                {
                    if (await ConfirmDeleteAsync(this, job.Issue + " · " + part.Name))
                        _session.Change(journal.WithGarage(garage with { Repairs = garage.Repairs.Remove(job) }));
                })
            } });
            rows.Add(Section(work));
        }
        rows.Add(Heading("Список покупок"));
        if (garage.Shopping.IsEmpty) rows.Add(Empty("В карточке детали выберите «Добавить в покупки»."));
        foreach (var key in garage.Shopping)
            rows.Add(Row("*,Auto", Link(Parts.Get(key).Name, () => OpenPart(key)), Link("Убрать", () =>
                _session.Change(journal.WithGarage(garage with { Shopping = garage.Shopping.Remove(key) })))));
        if (garage.Repairs.Any(r => r.EntryId != null))
        {
            rows.Add(Heading("Завершённые работы"));
            foreach (var repair in garage.Repairs.Where(r => r.EntryId != null).Reverse())
            {
                var entry = journal.Entries.Single(e => e.Id == repair.EntryId);
                rows.Add(Row("*,Auto,Auto", Detail(entry.Title, Labels.Date(entry.Date)), Text(Labels.Money(entry.Amount), "accentText"),
                    Link("История детали", () => OpenPart(repair.Part))));
            }
        }
    }
}
