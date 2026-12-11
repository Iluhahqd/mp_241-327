using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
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
    private Page _page = Page.Forecast;

    private enum Page { Forecast, Journal, Plans }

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

        SetTheme();
        SwitchPage(Page.Forecast);
        Status.Text = "Можно испытать прогноз на демоданных или создать свой журнал.";
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        Closing += OnClosing;
        _ready = true;
    }

    private void SwitchPage(Page page)
    {
        _page = page;
        ForecastPage.IsVisible = page == Page.Forecast;
        JournalPage.IsVisible = page == Page.Journal;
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
        FileLabel.Text = _session.IsDirty ? $"{name} · изменён" : name;
        Title = _session.IsDirty ? "Автопульс — журнал автомобиля *" : "Автопульс — журнал автомобиля";

        switch (_page)
        {
            case Page.Forecast:
                RenderForecast(journal);
                break;
            case Page.Journal:
                RenderJournal(journal);
                break;
            case Page.Plans:
                RenderPlans(journal);
                break;
        }
    }

    private void ShowForecast(object? sender, RoutedEventArgs args) => SwitchPage(Page.Forecast);
    private void ShowJournal(object? sender, RoutedEventArgs args) => SwitchPage(Page.Journal);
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

    private async void RenameCar(object? sender, RoutedEventArgs args)
    {
        if (await JournalDialogs.EditCarAsync(this, _session.Current) is { } journal && journal.Car != _session.Current.Car)
        {
            _session.Change(journal);
            Status.Text = "Название автомобиля сохранено в текущем журнале.";
        }
    }

    private async Task EditEntryAsync(JournalEntry? entry = null, MaintenancePlan? complete = null)
    {
        if (await JournalDialogs.EditEntryAsync(this, _session.Current, Today, entry, complete) is { } journal)
        {
            if (entry is null)
                _entryPage = 0;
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

    private async Task NewAsync()
    {
        if (_fileOperation)
            return;

        _fileOperation = true;
        try
        {
            if (await JournalDialogs.EditCarAsync(this, null) is { } journal && await ResolveUnsavedAsync())
            {
                OpenSession(journal, null);
                Status.Text = "Новый журнал создан. Добавьте записи о пробеге и работы в регламент.";
            }
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task OpenAsync()
    {
        if (_fileOperation)
            return;

        _fileOperation = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Открыть автожурнал",
                FileTypeFilter = [JournalFileType]
            });
            if (files.Count == 0)
                return;
            if (files[0].TryGetLocalPath() is not { } path)
            {
                Status.Text = "Выберите локальный файл журнала.";
                return;
            }

            var journal = await JournalFile.ReadAsync(path);
            if (!await ResolveUnsavedAsync())
                return;
            if (string.Equals(path, _session.Path, OperatingSystem.IsWindows() ?
                    StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                journal = await JournalFile.ReadAsync(path);

            OpenSession(journal, path);
            Status.Text = $"Открыт файл «{Path.GetFileName(path)}».";
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            await JournalDialogs.ShowMessageAsync(this, "Не удалось открыть журнал", error.Message);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private void OpenSession(Journal journal, string? path)
    {
        _entryPage = 0;
        _isDemo = false;
        _session.Open(journal, path);
    }

    private async Task SaveAsync(bool saveAs)
    {
        if (_fileOperation)
            return;

        _fileOperation = true;
        try
        {
            await WriteAsync(saveAs);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task<bool> WriteAsync(bool saveAs)
    {
        try
        {
            var path = saveAs ? null : _session.Path;
            if (path is null)
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Сохранить автожурнал",
                    SuggestedFileName = _session.Path is { } current ? Path.GetFileName(current) : "journal.autopulse.json",
                    DefaultExtension = "json",
                    FileTypeChoices = [JournalFileType],
                    ShowOverwritePrompt = true
                });
                if (file is null)
                    return false;
                if (file.TryGetLocalPath() is not { } localPath)
                {
                    Status.Text = "Выберите локальную папку для сохранения.";
                    return false;
                }
                path = localPath;
            }

            var snapshot = _session.Current;
            await JournalFile.WriteAsync(path, snapshot);
            _isDemo = false;
            _session.MarkSaved(snapshot, path);
            Status.Text = $"Сохранено в «{Path.GetFileName(path)}».";
            return true;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            await JournalDialogs.ShowMessageAsync(this, "Не удалось сохранить журнал", error.Message);
            return false;
        }
    }

    private async Task<bool> ResolveUnsavedAsync()
    {
        if (!_session.IsDirty)
            return true;

        var decision = await JournalDialogs.AskSaveAsync(this);
        return decision == SaveDecision.Discard || decision == SaveDecision.Save && await WriteAsync(saveAs: false);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (_allowClose)
            return;

        args.Cancel = _fileOperation || _confirmingClose || _session.IsDirty || _settingsGate.CurrentCount == 0;
        if (!args.Cancel || _fileOperation || _confirmingClose)
            return;

        _confirmingClose = true;
        try
        {
            if (!await ResolveUnsavedAsync())
                return;

            await _settingsGate.WaitAsync();
            _settingsGate.Release();
            _allowClose = true;
            Dispatcher.UIThread.Post(Close);
        }
        finally
        {
            _confirmingClose = false;
        }
    }

    private async void OnShortcut(object? sender, KeyEventArgs args)
    {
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

    private static bool IsFileProblem(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException;
}
