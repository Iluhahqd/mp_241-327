using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AutoPulse.Core;

namespace AutoPulse.Desktop;

public partial class MainWindow
{
    private const int EntryPageSize = 16;

    private void RenderForecast(Journal journal)
    {
        var today = Today;
        var comparison = Enum.GetValues<DrivingPace>()
            .Select(pace => (Pace: pace, Result: _planner.Calculate(journal, today, _preferences.Days, pace))).ToArray();
        var active = comparison.Single(item => item.Pace == _preferences.Pace).Result;
        var baseline = comparison.Single(item => item.Pace == DrivingPace.Typical).Result;
        var max = comparison.Max(item => item.Result.Reserve);
        if (max == 0)
            max = 1;

        ReserveLabel.Text = Labels.Money(active.Reserve);
        var count = active.Items.Count(item => item.IsWithin(active.Through));
        ReserveDetail.Text = $"Работ в резерве: {count} · до {Labels.Date(active.Through)}";
        var difference = active.Reserve - baseline.Reserve;
        ReserveDifference.Text = active.BaselineKmPerDay is null
            ? "Для расчёта темпа нужны записи о пробеге за разные даты."
            : active.BaselineKmPerDay == 0
                ? "Между учтёнными датами пробег не изменился."
                : difference != 0
                    ? $"К обычному темпу: {(difference < 0 ? "−" : "+")}{Labels.Money(Math.Abs(difference))}"
                    : $"Обычный темп по журналу: {Labels.Rate(active.BaselineKmPerDay.Value)}";

        ScenarioRows.Children.Clear();
        foreach (var (pace, result) in comparison)
            ScenarioRows.Children.Add(ScenarioButton(pace, result, max));

        ForecastRows.Children.Clear();
        if (active.Items.Any(item => item.Date is null))
            ForecastRows.Children.Add(Empty("Работы без даты пока не входят в резерв. Добавьте показания одометра за разные дни."));
        if (active.Items.Count == 0)
        {
            ForecastRows.Children.Add(Empty("Нажмите «+ Работа» и укажите, когда и при каком пробеге вы проходили ТО."));
            return;
        }

        foreach (var item in active.Items)
        {
            var due = item.Date is { } date ? Labels.Date(date) : "Без даты";
            var info = item.Date switch
            {
                null => "",
                var whenDue when whenDue < today => " · срок прошёл",
                var whenDue when whenDue > active.Through => " · за горизонтом",
                _ => " · в резерве"
            };

            var day = Text(due, item.Date < today ? "overdue" : item.IsWithin(active.Through) ? "accentText" : "muted");
            day.FontWeight = FontWeight.Bold;
            var description = Detail(item.Plan.Title, Labels.Reason(item.Reason) + info);
            var amount = Text(Labels.Money(item.Plan.Budget), item.IsWithin(active.Through) ? "" : "muted");
            amount.FontWeight = FontWeight.Bold;
            amount.HorizontalAlignment = HorizontalAlignment.Right;

            ForecastRows.Children.Add(Row("120,*,Auto", day, description, amount));
        }
    }

    private Button ScenarioButton(DrivingPace pace, ForecastResult result, decimal max)
    {
        var name = pace switch
        {
            DrivingPace.Calm => "Езжу реже",
            DrivingPace.Busy => "Езжу чаще",
            _ => "Как обычно"
        };
        var rate = result.ScenarioKmPerDay is { } value ? Labels.Rate(value) : "Нет темпа";
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        var label = Text(name, "", 13);
        label.FontWeight = FontWeight.Bold;
        var values = Text($"{rate}  ·  {Labels.Money(result.Reserve)}", "muted", 11);
        Grid.SetColumn(values, 1);
        heading.Children.Add(label);
        heading.Children.Add(values);
        var bar = new ProgressBar { Maximum = (double)max, Value = (double)result.Reserve, Height = 4, CornerRadius = new CornerRadius(2) };
        AutomationProperties.SetName(bar, $"Резерв: {Labels.Money(result.Reserve)}");
        var button = new Button
        {
            Classes = { "scenario" },
            Padding = new Thickness(8, 6),
            Content = new StackPanel { Spacing = 5, Children = { heading, bar } }
        };
        button.Classes.Set("selected", _preferences.Pace == pace);
        AutomationProperties.SetName(button, name);
        button.Click += async (_, _) =>
        {
            if (_preferences.Pace == pace)
                return;

            _preferences = _preferences with { Pace = pace };
            RenderForecast(_session.Current);
            if (_page == Page.Home) RenderHome(_session.Current);
            ScenarioRows.Children.OfType<Button>().FirstOrDefault(item => item.Classes.Contains("selected"))?.Focus();
            await SavePreferencesAsync();
        };
        return button;
    }

    private void RenderJournal(Journal journal)
    {
        var category = CategoryBox.SelectedIndex;
        var search = SearchBox.Text?.Trim() ?? "";
        var entries = Report(journal).Entries.Reverse()
            .Where(entry => category <= 0 || (int)entry.Category == category - 1)
            .Where(entry => entry.Title.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var pageCount = Math.Max(1, (entries.Length + EntryPageSize - 1) / EntryPageSize);
        _entryPage = Math.Clamp(_entryPage, 0, pageCount - 1);
        JournalSummary.Text = $"{Labels.Money(entries.Sum(entry => entry.Amount))} · Записей: {entries.Length}";
        PageLabel.Text = $"{_entryPage + 1} / {pageCount}";
        PreviousPage.IsEnabled = _entryPage > 0;
        NextPage.IsEnabled = _entryPage + 1 < pageCount;
        JournalRows.Children.Clear();

        foreach (var entry in entries.Skip(_entryPage * EntryPageSize).Take(EntryPageSize))
        {
            var date = Text(Labels.Date(entry.Date), "muted");
            var description = Detail(entry.Title, $"{Labels.Category(entry.Category)} · {Labels.Distance(entry.Odometer)}");
            var money = Text(Labels.Money(entry.Amount), "");
            money.FontWeight = FontWeight.Bold;
            money.HorizontalAlignment = HorizontalAlignment.Right;
            JournalRows.Children.Add(Row("106,*,108,Auto", date, description, money,
                Actions(RowButton("Изменить", () => EditEntryAsync(entry)), RowButton("Удалить", () => RemoveEntryAsync(entry)))));
        }

        if (entries.Length == 0)
            JournalRows.Children.Add(Empty(journal.Entries.Count == 0 ? "Добавьте первую запись о расходах или пробеге."
                : "Записей по этим условиям нет. Измените фильтры или нажмите «Сбросить»."));
    }

    private void RenderPlans(Journal journal)
    {
        PlansRows.Children.Clear();
        foreach (var plan in journal.Plans)
        {
            var detail = Detail(plan.Title,
                $"Каждые {Labels.Period(plan)} · последнее: {Labels.Date(plan.LastDate)} / {Labels.Distance(plan.LastOdometer)}");
            var budget = Text(Labels.Money(plan.Budget), "muted");
            budget.HorizontalAlignment = HorizontalAlignment.Right;
            var complete = RowButton("Выполнено", () => EditEntryAsync(complete: plan));
            complete.Classes.Add("primary");
            PlansRows.Children.Add(Row("*,91,Auto", detail, budget,
                Actions(complete, RowButton("Изменить", () => EditPlanAsync(plan)),
                    RowButton("Удалить", () => RemovePlanAsync(plan)))));
        }

        if (journal.Plans.Count == 0)
            PlansRows.Children.Add(Empty("Добавьте первую работу и задайте интервал обслуживания."));
    }

    private void FilterChanged(object? sender, SelectionChangedEventArgs args)
    {
        _entryPage = 0;
        if (_ready && _page == Page.Journal)
            RenderJournal(_session.Current);
    }

    private void PreviousEntries(object? sender, RoutedEventArgs args)
    {
        _entryPage--;
        RenderJournal(_session.Current);
        BodyScroll.Offset = new Vector(0, 0);
    }

    private void NextEntries(object? sender, RoutedEventArgs args)
    {
        _entryPage++;
        RenderJournal(_session.Current);
        BodyScroll.Offset = new Vector(0, 0);
    }

    private static Border Row(string columns, params Control[] controls)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 8 };
        for (var index = 0; index < controls.Length; index++)
        {
            Grid.SetColumn(controls[index], index);
            grid.Children.Add(controls[index]);
        }
        return new Border { Classes = { "dataRow" }, Child = grid };
    }

    private static TextBlock Empty(string value) => new()
    {
        Text = value, TextWrapping = TextWrapping.Wrap, Classes = { "muted" }, Margin = new Thickness(5, 8)
    };

    private static TextBlock Text(string value, string style, int size = 13)
    {
        var text = new TextBlock
        {
            Text = value, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        if (style.Length > 0)
            text.Classes.Add(style);

        return text;
    }

    private static StackPanel Detail(string title, string subtitle)
    {
        var main = Text(title, "");
        main.FontWeight = FontWeight.Bold;
        ToolTip.SetTip(main, title);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2,
            Children = { main, Text(subtitle, "muted", 11) } };
    }

    private static StackPanel Actions(params Button[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        foreach (var button in buttons)
            panel.Children.Add(button);

        return panel;
    }

    private static Button RowButton(string title, Func<Task> action)
    {
        var button = new Button { Content = title, Classes = { "flat" }, FontSize = 12, Padding = new Thickness(7, 5) };
        button.Click += async (_, _) => await action();
        return button;
    }
}
