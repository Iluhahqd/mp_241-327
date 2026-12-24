using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AutoPulse.Core;
using AutoPulse.Desktop.Studio;
using static AutoPulse.Desktop.JournalDialogs;

namespace AutoPulse.Desktop;

public partial class MainWindow
{
    private enum Mode { Overview, Body, Cabin, Service, Damage }
    private Mode _mode;
    private Guid? _inspectionId;
    private string? _part;
    private bool _fullScreen;
    private WindowState _previousState;
    private Inspection? Inspection => _session.Current.Garage.Inspections.FirstOrDefault(i => i.Id == _inspectionId);
    private static readonly Vector3 Red = CarView.Rgb("#FF4A45"), Gold = CarView.Rgb("#FFC352"), Green = CarView.Rgb("#46E6AD");

    private static Button Link(string title, Action action, string style = "flat")
    {
        var button = new Button { Content = title, Classes = { style }, FontSize = 13, Padding = new Thickness(10, 7) };
        button.Click += (_, _) => action();
        return button;
    }

    private static Border Section(Control control) => new() { Classes = { "card" }, Padding = new Thickness(18, 14), Child = control };

    private static Grid Columns(string widths, params Control[] items)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths), ColumnSpacing = 12 };
        for (int i = 0; i < items.Length; i++)
        {
            Grid.SetColumn(items[i], i);
            grid.Children.Add(items[i]);
        }
        return grid;
    }

    private static TextBlock Heading(string title) => new() { Text = title, Classes = { "section" } };
    private static TextBlock TitleText(string title) => new() { Text = title, Classes = { "title" } };

    private void SetUpStudio()
    {
        ModelPicker.ItemsSource = Bodies.Select(name => "3D  ·  " + name).ToArray();
        ModelPicker.SelectionChanged += (_, _) =>
        {
            var journal = _session.Current;
            if (Inspection != null || ModelPicker.SelectedIndex < 0 || (int)journal.Garage.Body == ModelPicker.SelectedIndex) return;
            _part = null;
            var style = (BodyStyle)ModelPicker.SelectedIndex;
            _session.Change(journal.WithGarage(journal.Garage with { Body = style }));
            Status.Text = "3D-модель изменена. Для поиска запчастей используются данные автомобиля из журнала.";
        };
        Scene.Hover += key => HoverLabel.Text = key is null ? "" : Parts.Get(key).Name;
        Scene.Pick += key => PickPart(key);
        string[] views = ["Под углом", "Спереди", "Сзади", "Сбоку", "Сверху"];
        for (int i = 0; i < views.Length; i++)
        {
            int index = i;
            Angles.Children.Add(Link(views[i], () =>
            {
                if (_mode == Mode.Cabin) SetMode(Mode.Overview);
                Scene.Preset(index);
            }));
        }
        SizeChanged += (_, _) => SizeStudio();
        SizeStudio();
    }

    private void SizeStudio()
    {
        var height = Bounds.Height > 0 ? Bounds.Height : Height;
        var compact = height < 728;
        MenuItems.Spacing = compact ? 1 : 4;
        MenuItems.Margin = new Thickness(13, compact ? 2 : 10);
        MenuFooter.Spacing = compact ? 3 : 10;
        CarBadge.Padding = new Thickness(11, compact ? 3 : 10);
        MileageLabel.IsVisible = !compact;
        CarLabel.IsVisible = !compact;
        foreach (var button in MenuItems.Children.OfType<Button>())
            button.Padding = new Thickness(10, compact ? 5 : 9);
        StudioLayout.Height = _fullScreen ? Math.Max(400, height - 4) : Math.Clamp(height * .51, 357, 620);
        PartDrawer.Width = Bounds.Width < 1110 ? 266 : 305;
        ModelLabel.FontSize = Bounds.Width < 1050 ? 22 : 28;
    }

    private void ExpandStudio(object? sender, RoutedEventArgs e) => SetFullScreen(!_fullScreen);
    private void SetFullScreen(bool full)
    {
        BodyScroll.Offset = default;
        _fullScreen = full;
        if (full) _previousState = WindowState;
        WindowState = full ? WindowState.FullScreen : _previousState;
        Shell.ColumnDefinitions[0].Width = new GridLength(full ? 0 : 206);
        Shell.RowDefinitions[0].Height = new GridLength(full ? 0 : 60);
        Shell.RowDefinitions[2].Height = new GridLength(full ? 0 : 32);
        Sidebar.IsVisible = Toolbar.IsVisible = Foot.IsVisible = GarageHeading.IsVisible = HomeInfo.IsVisible = !full;
        PageHost.Margin = full ? default : new Thickness(26, 18, 26, 22);
        PageHost.MaxWidth = full ? double.PositiveInfinity : 1400;
        SizeStudio();
    }

    private void ResetCamera(object? sender, RoutedEventArgs e)
    {
        Scene.Reset();
        SetMode(Mode.Overview);
    }

    private void ClearStudio()
    {
        _inspectionId = null;
        _mode = Mode.Overview;
        _part = null;
        Scene.Reset();
    }

    private void Navigate(object? sender, RoutedEventArgs e)
    {
        ClearStudio();
        ResetQuiz();
        SwitchPage(sender == WorkshopNav ? Page.Workshop : sender == InspectNav ? Page.Inspect :
            sender == SafetyNav ? Page.Safety : Page.Home);
    }

    private void SetMode(Mode mode)
    {
        _mode = mode;
        _part = null;
        Scene.Select(null);
        Scene.Preset(mode == Mode.Cabin ? 5 : 0);
        RefreshPage();
    }

    private void PickPart(string? key)
    {
        _part = key;
        Scene.Select(key);
        if (key is null) Scene.Preset(_mode == Mode.Cabin ? 5 : 0);
        else BodyScroll.Offset = default;
        RenderDrawer(_session.Current);
    }

    private void RenderHome(Journal journal)
    {
        var garage = journal.Garage;
        var inspection = Inspection;
        var body = inspection?.Body ?? garage.Body;
        ModelLabel.Text = inspection?.Car ?? journal.Car;
        ModelPicker.IsVisible = inspection == null;
        if (inspection == null) ModelPicker.SelectedIndex = (int)body;
        string bodyName = body switch
        {
            BodyStyle.Hatchback => "Хэтчбек", BodyStyle.Sedan => "Седан", _ => "Внедорожник"
        };
        var caption = journal.Car == Bodies[(int)body] ? bodyName : "Автомобиль в журнале";
        YearLabel.Text = inspection is not null
            ? $"{Bodies[(int)body]}   /   Осмотр · {Labels.Date(inspection.Date)}"
            : $"{caption}   /   {garage.Year?.ToString() ?? "Год не указан"}" + (_isDemo ? "   /   Демо" : "");
        Look.IsVisible = inspection == null;
        var forecast = _planner.Calculate(journal, Today, _preferences.Days, _preferences.Pace);
        var marks = new Dictionary<string, Vector3>();
        if (inspection != null)
            foreach (var f in inspection.Findings) marks[f.Part] = f.State == States[0] ? Green : Gold;
        else if (_mode == Mode.Damage)
            foreach (var r in garage.Pending.Where(r => r.Severity > 0).OrderBy(r => r.Severity))
                marks[r.Part] = r.Severity == 1 ? Gold : Red;
        else if (_mode == Mode.Service)
            foreach (var item in forecast.Items.Reverse())
                if (item.Plan.Part is { } key)
                    marks[key] = item.Date is null ? new Vector3(142) : item.Date <= Today ? Red
                        : item.IsWithin(forecast.Through) ? Gold : Green;

        StudioFrame.Background = new RadialGradientBrush
        {
            Center = new RelativePoint(.52, .51, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(.52, .51, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(.68, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(.75, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse(_preferences.Light ? "#FFFFFF" : "#354F6D"), 0),
                new GradientStop(Color.Parse(_preferences.Light ? "#E0EAF5" : "#172639"), .67),
                new GradientStop(Color.Parse(_preferences.Light ? "#CCDBEC" : "#101925"), 1)
            }
        };
        var switchedBody = Scene.Body != body;
        if (switchedBody) _part = null;
        Scene.Configure(body, garage.Paint, garage.Rims, _preferences.Light, marks,
            inspection is null ? garage.RimDesign : RimDesign.Factory);
        if (switchedBody && _mode == Mode.Cabin) Scene.Preset(5);
        Scene.Select(_part, false);
        Modes.Children.Clear();
        if (inspection != null)
            Modes.Children.Add(Link("Все осмотры", () => Navigate(InspectNav, new RoutedEventArgs())));
        else
        {
            string[] modes = ["Обзор", "Кузов", "Салон", "Обслуживание", "Повреждения"];
            foreach (Mode mode in Enum.GetValues<Mode>())
                Modes.Children.Add(Link(modes[(int)mode], () => SetMode(mode), mode == _mode ? "selected" : "flat"));
        }
        RenderDrawer(journal);
        PaintBar.Children.Clear();
        Summary.Children.Clear();
        if (inspection is not null)
        {
            RenderFindings(inspection);
            return;
        }
        Palette("Кузов", garage.Paint, ["#5695CD", "#C8D3E0", "#32455C", "#BF3A42", "#216F72", "#CA8650"], false);
        Palette("Диски", garage.Rims, ["#BAC4D1", "#4D5766", "#BB966B"], true);
        var rims = Choice(["Штатные", "5 спиц", "12 спиц"], (int)garage.RimDesign);
        rims.MinWidth = 125;
        rims.Margin = new Thickness(0, 1, 14, 1);
        Avalonia.Automation.AutomationProperties.SetName(rims, "Дизайн дисков");
        ToolTip.SetTip(rims, "Дизайн дисков");
        rims.SelectionChanged += (_, _) =>
        {
            if (rims.SelectedIndex >= 0 && rims.SelectedIndex != (int)garage.RimDesign)
                _session.Change(journal.WithGarage(garage with { RimDesign = (RimDesign)rims.SelectedIndex }));
        };
        PaintBar.Children.Add(rims);
        PaintBar.Children.Add(Link("Каталог деталей", () => SetMode(Mode.Body), "selected"));
        var report = new ExpenseReport(journal, Today);
        var next = forecast.Items.FirstOrDefault();
        var mileage = forecast.LatestReading is { } reading ? Labels.Distance(reading.Odometer) : "Нет данных";
        Summary.Children.Add(Section(Columns("*,*,*,*",
            Metric("Пробег", mileage, Page.Journal),
            Metric("Ближайшее ТО", next?.Date is { } date ? Labels.Date(date) : "Нет даты", Page.Forecast),
            Metric("Расходы за всё время", Labels.Money(report.Total), Page.Expenses),
            Metric($"Резерв на {_preferences.Days} дн.", Labels.Money(forecast.Reserve), Page.Forecast))));
        var rows = new StackPanel { Spacing = 4 };
        if (_mode == Mode.Damage)
        {
            rows.Children.Add(Columns("*,Auto", Heading("Карта повреждений"), Link("К смете", () => SwitchPage(Page.Workshop))));
            rows.Children.Add(Empty("Жёлтый — лёгкое повреждение, красный — среднее или сильное."));
            foreach (var repair in garage.Pending.Where(r => r.Severity > 0))
                rows.Children.Add(Link(Parts.Get(repair.Part).Name + " · " + repair.Issue, () => PickPart(repair.Part)));
            if (marks.Count == 0) rows.Children.Add(Empty("Повреждений пока нет. Нажмите на деталь, чтобы добавить отметку."));
        }
        else
        {
            rows.Children.Add(Columns("*,Auto", Heading("Предстоящие работы"), Link("Весь регламент", () => SwitchPage(Page.Plans))));
            if (_mode == Mode.Service)
                rows.Children.Add(Empty($"Красный — срок наступил, жёлтый — в пределах {_preferences.Days} дней, зелёный — позднее, серый — нет даты. Укажите деталь в регламенте."));
            foreach (var item in forecast.Items.Take(_mode == Mode.Service ? 200 : 3))
            {
                Control label = item.Plan.Part is { } key ? Link(item.Plan.Title, () => PickPart(key)) : Text(item.Plan.Title, "");
                rows.Children.Add(Row("*,150,120", label, Text(item.Date is { } when ? Labels.Date(when) : "Нет даты",
                    item.Date <= Today ? "overdue" : "muted"), Text(Labels.Money(item.Plan.Budget), "accentText")));
            }
            if (next is null) rows.Children.Add(Empty("Добавьте работу в регламент, чтобы увидеть сроки и резерв."));
        }
        Summary.Children.Add(Section(rows));
    }

    private Button Metric(string name, string value, Page page)
    {
        var metric = Heading(value);
        var button = Link(name, () => SwitchPage(page), "navigation");
        button.Content = new StackPanel { Spacing = 4, Children = { Text(name, "muted", 12), metric } };
        button.Padding = new Thickness(2, 4);
        return button;
    }

    private void Palette(string label, string selected, string[] colors, bool rims)
    {
        var palette = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(3, 3, 18, 3) };
        palette.Children.Add(Text(label, "muted"));
        if (!colors.Contains(selected)) colors = [selected, .. colors];
        foreach (string color in colors)
        {
            var button = Link(color, () =>
            {
                var journal = _session.Current;
                _session.Change(journal.WithGarage(rims ? journal.Garage with { Rims = color } : journal.Garage with { Paint = color }));
            });
            button.Content = new Border { Width = 19, Height = 19, CornerRadius = new CornerRadius(11), Background = Brush.Parse(color) };
            button.Padding = new Thickness(3);
            button.CornerRadius = new CornerRadius(16);
            button.BorderThickness = new Thickness(2);
            if (color == selected) button.BorderBrush = Brush.Parse(_preferences.Light ? "#00709A" : "#63DFFF");
            ToolTip.SetTip(button, label + " · " + color);
            Avalonia.Automation.AutomationProperties.SetName(button, label + " " + color);
            palette.Children.Add(button);
        }
        PaintBar.Children.Add(palette);
    }
}
