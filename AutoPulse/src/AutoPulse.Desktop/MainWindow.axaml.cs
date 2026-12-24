using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using AutoPulse.Core;

namespace AutoPulse.Desktop;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType JournalFileType = new("Автожурнал")
    {
        Patterns = ["*.autopulse.json", "*.json"]
    };
    private static readonly int[] Horizons = [30, 90, 180];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private readonly JournalSession _session = new(DemoJournal.Create(Today));
    private readonly IMaintenanceForecast _planner = new MaintenanceForecast();
    private readonly SemaphoreSlim _settingsGate = new(1);
    private readonly Func<Preferences, Task> _savePreferences;
    private Preferences _preferences;
    private bool _ready;
    private bool _isDemo = true;
    private bool _fileOperation;
    private bool _confirmingClose;
    private bool _allowClose;
    private int _entryPage;
    private Page _page = Page.Home;

    private enum Page { Home, Forecast, Journal, Expenses, Plans, Workshop, Inspect, Safety }

    public MainWindow() : this(Preferences.Load(), preferences => preferences.SaveAsync())
    {
    }

    internal MainWindow(Preferences preferences, Func<Preferences, Task> savePreferences)
    {
        _preferences = preferences;
        _savePreferences = savePreferences;
        InitializeComponent();
        _session.Changed += (_, _) => RefreshPage();

        ThemeBox.SelectedIndex = _preferences.Light ? 1 : 0;
        HorizonBox.SelectedIndex = Array.IndexOf(Horizons, _preferences.Days);
        CategoryBox.ItemsSource = new[] { "Все расходы" }.Concat(
            Enum.GetValues<JournalCategory>().Select(Labels.Category)).ToArray();
        CategoryBox.SelectedIndex = 0;
        JournalPeriod.ItemsSource = PeriodLabels;
        ReportPeriod.ItemsSource = PeriodLabels;
        JournalPeriod.SelectedIndex = ReportPeriod.SelectedIndex = 0;

        SetTheme();
        SetUpStudio();
        SwitchPage(Page.Home);
        Status.Text = "Мышь — вращение   ·   Колесо — масштаб   ·   Правая кнопка — сдвиг   ·   F11 — во весь экран";
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        Closing += OnClosing;
        _ready = true;
    }

    private void SwitchPage(Page page)
    {
        if (_fullScreen && page != Page.Home) SetFullScreen(false);
        _page = page;
        HomePage.IsVisible = page == Page.Home;
        ToolsPage.IsVisible = page is Page.Workshop or Page.Inspect or Page.Safety;
        HomeNav.Classes.Set("selected", HomePage.IsVisible && _inspectionId is null);
        WorkshopNav.Classes.Set("selected", page == Page.Workshop);
        InspectNav.Classes.Set("selected", page == Page.Inspect || page == Page.Home && _inspectionId is not null);
        SafetyNav.Classes.Set("selected", page == Page.Safety);
        ForecastPage.IsVisible = page == Page.Forecast;
        JournalPage.IsVisible = page == Page.Journal;
        ExpensesPage.IsVisible = page == Page.Expenses;
        ExpensesNav.Classes.Set("selected", ExpensesPage.IsVisible);
        PlansPage.IsVisible = page == Page.Plans;
        ForecastNav.Classes.Set("selected", ForecastPage.IsVisible);
        JournalNav.Classes.Set("selected", JournalPage.IsVisible);
        PlansNav.Classes.Set("selected", PlansPage.IsVisible);
        BodyScroll.Offset = new Vector(0, 0);
        RefreshPage();
    }

    private void RefreshPage()
    {
        var journal = _session.Current;
        CarLabel.Text = journal.Car;
        MileageLabel.Text = journal.Entries.LastOrDefault(entry => entry.Date <= Today) is { } reading
            ? $"{Labels.Distance(reading.Odometer)} · {Labels.Date(reading.Date)}"
            : "Пробег пока не указан";

        var name = _session.Path is { } path ? Path.GetFileName(path) : _isDemo ? "Демонстрационный журнал" : "Новый автожурнал";
        if (_isDemo && _session.Path != null) name += " · Демо";
        FileLabel.Text = _session.IsDirty ? $"{name} · изменён" : name;
        Title = _session.IsDirty ? "Автопульс — журнал автомобиля *" : "Автопульс — журнал автомобиля";

        switch (_page)
        {
            case Page.Home:
                RenderHome(journal);
                break;
            case Page.Workshop:
                RenderWorkshop(journal);
                break;
            case Page.Inspect:
                RenderInspections(journal);
                break;
            case Page.Safety:
                RenderSafety();
                break;
            case Page.Forecast:
                RenderForecast(journal);
                break;
            case Page.Journal:
                RenderJournal(journal);
                break;
            case Page.Expenses:
                RenderExpenses(journal);
                break;
            case Page.Plans:
                RenderPlans(journal);
                break;
        }
    }

    private void ShowForecast(object? sender, RoutedEventArgs args) => SwitchPage(Page.Forecast);
    private void ShowJournal(object? sender, RoutedEventArgs args) => SwitchPage(Page.Journal);
    private void ShowExpenses(object? sender, RoutedEventArgs args) => SwitchPage(Page.Expenses);
    private void ResetFilters(object? sender, RoutedEventArgs args) => ClearFilters();
    private void ShowPlans(object? sender, RoutedEventArgs args) => SwitchPage(Page.Plans);

    private void SetTheme()
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = _preferences.Light ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    private async void ThemeChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (!_ready || ThemeBox.SelectedIndex < 0)
            return;

        _preferences = _preferences with { Light = ThemeBox.SelectedIndex == 1 };
        SetTheme();
        RefreshPage();
        await SavePreferencesAsync();
    }

    private async void HorizonChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (!_ready || HorizonBox.SelectedIndex < 0)
            return;

        _preferences = _preferences with { Days = Horizons[HorizonBox.SelectedIndex] };
        RefreshPage();
        await SavePreferencesAsync();
    }

    private async Task SavePreferencesAsync()
    {
        await _settingsGate.WaitAsync();
        try
        {
            await _savePreferences(_preferences);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Не удалось сохранить настройки. {error.Message}";
        }
        finally
        {
            _settingsGate.Release();
        }
    }

    private async void AddEntry(object? sender, RoutedEventArgs args) => await EditEntryAsync();
    private async void AddPlan(object? sender, RoutedEventArgs args) => await EditPlanAsync();
    private async void NewJournal(object? sender, RoutedEventArgs args) => await NewAsync();
    private async void OpenJournal(object? sender, RoutedEventArgs args) => await OpenAsync();
    private async void SaveJournal(object? sender, RoutedEventArgs args) => await SaveAsync(saveAs: false);
    private async void SaveJournalAs(object? sender, RoutedEventArgs args) => await SaveAsync(saveAs: true);
    private async void ShowHelp(object? sender, RoutedEventArgs args) => await JournalDialogs.ShowHelpAsync(this);

    private async void LoadDemo(object? sender, RoutedEventArgs args)
    {
        if (_fileOperation || !await ResolveUnsavedAsync())
            return;

        OpenSession(DemoJournal.Create(Today), null, demo: true);
        SwitchPage(Page.Home);
        Status.Text = "Открыт пример. Сравните три сценария поездок.";
    }

    private async void RenameCar(object? sender, RoutedEventArgs args)
    {
        if (await JournalDialogs.EditCarAsync(this, _session.Current) is { } journal && (journal.Car != _session.Current.Car || journal.Garage != _session.Current.Garage))
        {
            _session.Change(journal);
            Status.Text = "Настройки автомобиля сохранены в текущем журнале.";
        }
    }

    private async Task EditEntryAsync(JournalEntry? entry = null, MaintenancePlan? complete = null)
    {
        if (await JournalDialogs.EditEntryAsync(this, _session.Current, Today, entry, complete) is { } journal)
        {
            if (entry is null)
                ClearFilters();
            _session.Change(journal);
            Status.Text = complete is not null ? "Работа отмечена выполненной. Следующий срок рассчитан."
                : entry is null ? "Запись добавлена в журнал." : "Запись обновлена.";
        }
    }

    private async Task EditPlanAsync(MaintenancePlan? plan = null)
    {
        if (await JournalDialogs.EditPlanAsync(this, _session.Current, Today, plan) is { } journal)
        {
            _session.Change(journal);
            Status.Text = plan is null ? "Работа добавлена в регламент." : "Регламент обновлён.";
        }
    }

    private async Task RemoveEntryAsync(JournalEntry entry)
    {
        if (await JournalDialogs.ConfirmDeleteAsync(this, entry.Title))
        {
            _session.Change(_session.Current.RemoveEntry(entry.Id));
            Status.Text = "Запись удалена.";
        }
    }

    private async Task RemovePlanAsync(MaintenancePlan plan)
    {
        if (await JournalDialogs.ConfirmDeleteAsync(this, plan.Title))
        {
            _session.Change(_session.Current.RemovePlan(plan.Id));
            Status.Text = "Работа удалена из регламента.";
        }
    }

    private async void ExplainForecast(object? sender, RoutedEventArgs args)
    {
        var forecast = _planner.Calculate(_session.Current, Today, _preferences.Days, _preferences.Pace);
        var speed = forecast.ScenarioKmPerDay is { } rate ? Labels.Rate(rate) : "нужны показания за две даты";
        var details = new List<string>();
        foreach (var item in forecast.Items.Where(item => item.IsWithin(forecast.Through)))
        {
            var plan = item.Plan;
            var limit = item.Reason == DueReason.Odometer && plan.IntervalKm is { } km
                ? $"порог {Labels.Distance(plan.LastOdometer + km)}"
                : Labels.Period(plan);
            details.Add($"{plan.Title} · {limit} · {Labels.Money(plan.Budget)}");
        }
        var explanation = $"Темп поездок по выбранному сценарию — {speed}.\n\n" +
            "Учитываем прирост пробега за последние 90 дней от последней отметки. " +
            "При выборе «Езжу реже» уменьшаем будущий темп на 40%, «Езжу чаще» увеличивает его на 40%.\n\n" +
            "Срок работы наступает при достижении заданного пробега или даты, что случится раньше. " +
            "В сумму входит одно ближайшее выполнение каждой работы, включая просроченные.\n\n" +
            $"До {Labels.Date(forecast.Through)} в резерве {Labels.Money(forecast.Reserve)}\n" +
            string.Join("\n", details);
        await JournalDialogs.ShowMessageAsync(this, "Как рассчитан прогноз", explanation);
    }

    private async void OnShortcut(object? sender, KeyEventArgs args)
    {
        if (_page == Page.Home && (args.Key == Key.F11 || args.Key == Key.Escape && _fullScreen))
        {
            SetFullScreen(!_fullScreen);
            args.Handled = true;
            return;
        }
        var ctrl = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        Func<Task>? execute = (args.Key, args.KeyModifiers) switch
        {
            (Key.F1, KeyModifiers.None) => () => JournalDialogs.ShowHelpAsync(this),
            (Key.N, var modifier) when modifier == ctrl => NewAsync,
            (Key.O, var modifier) when modifier == ctrl => OpenAsync,
            (Key.S, var modifier) when modifier == ctrl => () => SaveAsync(false),
            (Key.S, var modifier) when modifier == (ctrl | KeyModifiers.Shift) => () => SaveAsync(true),
            (Key.E, var modifier) when modifier == ctrl => () => EditEntryAsync(),
            _ => null
        };
        if (execute is not null)
        {
            args.Handled = true;
            await execute();
        }
    }
}
