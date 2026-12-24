using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AutoPulse.Core;

namespace AutoPulse.Desktop;

public partial class MainWindow
{
    private static readonly int?[] Periods = [null, 30, 90, 180];
    private static readonly string[] PeriodLabels = ["За всё время", "За 30 дней", "За 90 дней", "За 180 дней"];
    private int _periodIndex;

    private ExpenseReport Report(Journal journal) => new(journal, Today, Periods[_periodIndex]);

    private void PeriodChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (!_ready || sender is not ComboBox box || box.SelectedIndex < 0 || box.SelectedIndex == _periodIndex)
            return;

        _periodIndex = box.SelectedIndex;
        JournalPeriod.SelectedIndex = ReportPeriod.SelectedIndex = _periodIndex;
        _entryPage = 0;
        RefreshPage();
    }

    private void RenderExpenses(Journal journal)
    {
        var report = Report(journal);
        TotalSpent.Text = Labels.Money(report.Total);
        Travelled.Text = report.Distance is { } km ? Labels.Distance(km) : "Нет данных";
        UnitCost.Text = report.CostPerKm is { } rate ? Labels.Money(rate) : "Нет данных";
        ReportHint.Text = report.CostPerKm is null
            ? "Для расчёта цены километра добавьте две записи с разным пробегом."
            : $"С {Labels.Date(report.Entries[0].Date)} по {Labels.Date(report.Entries[^1].Date)}  ·  " +
              $"{TotalSpent.Text} ÷ {Travelled.Text} = {UnitCost.Text} за км";

        var daily = report.Entries.GroupBy(e => e.Date)
            .Select(day => (day.Key, day.Sum(e => e.Amount))).ToArray();
        ChartBox.IsVisible = daily.Length >= 2 && report.Total > 0;
        if (ChartBox.IsVisible)
        {
            FromDate.Text = Labels.Date(daily[0].Key);
            ThroughDate.Text = Labels.Date(daily[^1].Key);
            Trend.SetData(daily, _preferences.Light, label => TrendHint.Text = label);
        }
        ExpenseRows.Children.Clear();
        if (report.Entries.Count == 0)
            ExpenseRows.Children.Add(Empty("За этот период нет записей. Выберите другой период или добавьте расход."));

        foreach (var category in report.Categories)
        {
            var percent = report.Total == 0 ? 0 : category.Amount * 100 / report.Total;
            var heading = Text(Labels.Category(category.Category), "", 14);
            heading.FontWeight = FontWeight.Bold;
            var bar = new ProgressBar
            {
                Value = (double)percent, Height = 9, CornerRadius = new CornerRadius(5),
                VerticalAlignment = VerticalAlignment.Center
            };
            var amount = Text(Labels.Money(category.Amount), "", 14);
            amount.HorizontalAlignment = HorizontalAlignment.Right;
            var line = Row("103,*,66,145", heading, bar, Text(Labels.Percent(percent), "muted"), amount);
            var open = new Button
            {
                Content = line, Classes = { "navigation" }, Padding = new Thickness(5, 3)
            };
            AutomationProperties.SetName(open, $"Показать записи категории «{heading.Text}»");
            open.Click += (_, _) =>
            {
                SearchBox.Text = "";
                CategoryBox.SelectedIndex = (int)category.Category + 1;
                _entryPage = 0;
                SwitchPage(Page.Journal);
            };
            ExpenseRows.Children.Add(open);
        }
    }

    private void SearchChanged(object? sender, TextChangedEventArgs args)
    {
        if (!_ready)
            return;

        _entryPage = 0;
        RenderJournal(_session.Current);
    }

    private void ClearFilters()
    {
        _entryPage = 0;
        SearchBox.Text = "";
        CategoryBox.SelectedIndex = 0;
        JournalPeriod.SelectedIndex = 0;
    }
}
