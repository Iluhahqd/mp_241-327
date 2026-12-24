using AutoPulse.Core;
using Avalonia.Controls;
using Avalonia.Layout;
using static AutoPulse.Desktop.JournalDialogs;

namespace AutoPulse.Desktop;

public partial class MainWindow
{
    private void OpenInspection(Guid id)
    {
        ClearStudio();
        _inspectionId = id;
        SwitchPage(Page.Home);
    }

    private void RenderInspections(Journal journal)
    {
        var rows = ToolsPage.Children;
        rows.Clear();
        rows.Add(Columns("*,Auto", TitleText("Осмотры перед покупкой"), Link("Новый осмотр", async () =>
        {
            if (await NewInspectionAsync(this, journal) is not { } changed) return;
            _session.Change(changed);
            OpenInspection(changed.Garage.Inspections[^1].Id);
        }, "primary")));
        rows.Add(Text("Каждый осмотр хранится отдельно. Замеры и предварительные суммы не влияют на журнал расходов.", "muted", 14));
        if (journal.Garage.Inspections.IsEmpty)
            rows.Add(Section(Empty("Создайте осмотр, укажите автомобиль и 3D-модель. Затем выберите деталь на модели и запишите состояние, показания толщиномера и стоимость восстановления.")));
        foreach (var inspection in journal.Garage.Inspections.OrderByDescending(i => i.Date))
        {
            var details = $"{Labels.Date(inspection.Date)}  /  {Bodies[(int)inspection.Body]}  /  Проверено · {inspection.Findings.Count}";
            var actions = new WrapPanel { Children =
            {
                Link("Открыть", () => OpenInspection(inspection.Id), "selected"),
                Link("PDF", () => Export(inspection)),
                Link("Удалить", async () =>
                {
                    if (await ConfirmDeleteAsync(this, inspection.Car))
                        _session.Change(journal.WithGarage(journal.Garage with
                        {
                            Inspections = journal.Garage.Inspections.Remove(inspection)
                        }));
                })
            } };
            rows.Add(Section(Columns("*,Auto", Detail(inspection.Car, details), actions)));
        }
    }

    private static string FindingDetails(Finding f) => string.Join("   /   ", new[]
    {
        f.Microns is { } microns ? $"{microns} мкм" : null, f.Cost is { } cost ? Labels.Money(cost) : "Нет цены", f.Comment
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private void RenderFindings(Inspection inspection)
    {
        var rows = Summary.Children;
        int defects = inspection.Findings.Count(f => f.State != States[0]);
        int priced = inspection.Findings.Count(f => f.Cost != null);
        rows.Add(Columns("*,Auto", Heading($"Замечания · {defects}    /    Осмотрено · {inspection.Findings.Count}"),
            Link("Отчёт в PDF", () => Export(inspection), "primary")));
        rows.Add(Text("Зелёный — заводское покрытие. Жёлтый — есть замечания. Цвет кузова — ещё не осмотрено.", "muted"));
        rows.Add(Heading(priced == 0 ? "Оценок стоимости пока нет" :
            $"Предварительно {Labels.Money(inspection.Total)}   /   С ценой · {priced} из {inspection.Findings.Count}"));
        foreach (var f in inspection.Findings.OrderBy(f => f.State == States[0]))
        {
            rows.Add(Row("*,Auto", Detail(Parts.Get(f.Part).Name + " · " + f.State, FindingDetails(f)),
                Actions(Link("На карте", () => PickPart(f.Part)), Link("Убрать", async () =>
                {
                    if (!await ConfirmDeleteAsync(this, Parts.Get(f.Part).Name)) return;
                    var journal = _session.Current;
                    _session.Change(journal.WithGarage(journal.Garage.Put(inspection with { Findings = inspection.Findings.Remove(f) })));
                }))));
        }
    }

    private Symptom? _rule;
    private string? _category;
    private bool _asked;
    private bool? _answer;
    private Advice? _advice;

    private void RenderSafety()
    {
        var rows = ToolsPage.Children;
        rows.Clear();
        rows.Add(TitleText("Можно ли продолжать движение?"));
        rows.Add(Text("Отвечайте только в безопасном месте на стоянке. При потере управления, дыме, запахе топлива или отказе тормозов нужна немедленная помощь.", "overdue", 14));
        rows.Add(Text("Опрос оценивает срочность. Сверьтесь с руководством автомобиля и обратитесь к специалисту для диагностики.", "muted"));
        if (_category is null)
        {
            rows.Add(Heading("Что вызывает беспокойство?"));
            var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2 };
            foreach (var group in Urgency.Rules.GroupBy(s => s.Category))
            {
                var button = Link(group.Key, () => { _category = group.Key; RenderSafety(); }, "navigation");
                button.Content = Section(Detail(group.Key, string.Join("  ·  ", group.Select(s => s.SymptomName))));
                button.Padding = new Avalonia.Thickness(4);
                grid.Children.Add(button);
            }
            rows.Add(grid);
            return;
        }
        rows.Add(Columns("*,Auto", Heading(_category), Link("Сначала", () =>
        {
            ResetQuiz();
            RenderSafety();
        }, "selected")));
        if (_rule is not { } rule)
        {
            foreach (var option in Urgency.Rules.Where(s => s.Category == _category))
                rows.Add(Link(option.SymptomName, () => { _rule = option; RenderSafety(); }, "navigation"));
            rows.Add(Empty("Если симптома нет в списке, данных для оценки недостаточно. " + Urgency.Stop));
            return;
        }
        if (_advice is null)
        {
            var question = _asked ? Urgency.DangerQuestion : rule.Question;
            rows.Add(Section(new StackPanel { Spacing = 17, Children =
            {
                Text(_asked ? "Уточнение" : rule.SymptomName, "accentText"), Heading(question),
                Actions(Link("Да", () => Reply(true), "selected"), Link("Нет", () => Reply(false), "selected"),
                    Link("Не уверен", () => Reply(null)))
            } }));
            return;
        }

        var map = new Studio.CarView { Height = 290 };
        var garage = _session.Current.Garage;
        var area = rule.Part == "engine" && garage.Body != BodyStyle.Crossover ? "hood" : rule.Part;
        map.Configure(garage.Body, garage.Paint, garage.Rims, _preferences.Light,
            new() { [area] = _advice.Critical ? Red : Gold }, garage.RimDesign);
        map.Select(area, false);
        if (rule.Part is "dash" or "steering") map.Preset(5);
        else if (area == "engine") map.Toggle("hood");
        else if (rule.Part == "wingBR") map.Preset(2);
        else if (rule.Part == "wheelBL") map.Preset(3);

        var result = new StackPanel { Spacing = 10, Children =
        {
            Text(_advice.Level, _advice.Critical ? "overdue" : "accentText", 19),
            Text(_advice.Reason, "", 15), Text(_advice.Action, "", 15),
            Text("Область на схеме · " + Parts.Get(rule.Part).Name + ". Сторона показана для ориентира.", "muted"),
            Link(rule.Source, () => Browse(new Uri(rule.Url)), "selected")
        } };
        rows.Add(Section(result));
        rows.Add(Section(map));
    }

    private void Reply(bool? answer)
    {
        if (_rule is null) return;
        if (!_asked && !(answer == true && _rule.Critical))
        {
            _asked = true;
            _answer = answer;
        }
        else
            _advice = Urgency.Evaluate(_rule, _asked ? _answer : answer, _asked ? answer : null);
        RenderSafety();
    }

    private void ResetQuiz()
    {
        _rule = null;
        _asked = false;
        _answer = null;
        _category = null;
        _advice = null;
    }
}
