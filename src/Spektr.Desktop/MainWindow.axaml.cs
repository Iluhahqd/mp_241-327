using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Spektr.Core;

namespace Spektr.Desktop;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType GradientFileType = new("Градиент Спектра")
    {
        Patterns = ["*.spektr.json", "*.json"]
    };

    private readonly GradientSession _session = new(GradientPresets.Default);
    private readonly SemaphoreSlim _settingsGate = new(1);
    private readonly List<(Button Button, GradientPreset Preset)> _paletteButtons = [];
    private Preferences _preferences = Preferences.Load();
    private bool _ready;
    private bool _synchronizingAngle;
    private bool _fileOperation;
    private bool _allowClose;
    private bool _confirmingClose;

    public MainWindow()
    {
        InitializeComponent();

        ThemeBox.SelectedIndex = (int)_preferences.Theme;
        ApplyPreferences();

        _session.Changed += (_, _) => RefreshPreview();
        AngleSlider.ValueChanged += (_, args) =>
        {
            if (!_synchronizingAngle)
                _session.Change(_session.Current.WithAngle((int)args.NewValue));
        };
        OnCommit(AngleInput, CommitAngle);

        CreatePalettes();
        RefreshPreview();
        RebuildRows();
        Status.Text = "Готово к редактированию";

        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        Closing += ClosingRequested;
        _ready = true;
    }

    private void RefreshPreview()
    {
        var gradient = _session.Current;
        PhoneGradient.Gradient = CanvasGradient.Gradient = RampGradient.Gradient = gradient;

        _synchronizingAngle = true;
        AngleSlider.Value = gradient.Angle;
        _synchronizingAngle = false;
        AngleInput.Text = gradient.Angle.ToString(CultureInfo.InvariantCulture);

        foreach (var (button, preset) in _paletteButtons)
            button.Classes.Set("selected", gradient.HasSameValues(preset.Gradient));

        var name = _session.FilePath is { } path ? Path.GetFileName(path) : "Новый градиент";
        FileLabel.Text = _session.IsDirty ? $"{name} • изменён" : name;
        Title = _session.IsDirty ? "Спектр — студия градиентов *" : "Спектр — студия градиентов";
    }

    private void CommitAngle()
    {
        if (TryNumber(AngleInput.Text, 360, out var angle))
            _session.Change(_session.Current.WithAngle(angle));
        else
            Status.Text = "Введите угол от 0 до 360°.";

        AngleInput.Text = _session.Current.Angle.ToString(CultureInfo.InvariantCulture);
    }

    private void CreatePalettes()
    {
        foreach (var preset in GradientPresets.All)
        {
            var swatch = new GradientSurface { Gradient = preset.Gradient, Height = 33, Radius = 7 };
            var name = new TextBlock { Text = preset.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            var content = new StackPanel { Spacing = 4, Children = { swatch, name } };
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(6, 5),
                Classes = { "palette" },
                Content = content
            };

            AutomationProperties.SetName(button, $"Палитра «{preset.Name}»");
            button.Click += (_, _) => SetGradient(preset.Gradient, $"Палитра «{preset.Name}»");
            PaletteGrid.Children.Add(button);
            _paletteButtons.Add((button, preset));
        }
    }

    private void SetGradient(Gradient gradient, string? status = null)
    {
        _session.Change(gradient);
        RebuildRows();
        if (status is not null)
            Status.Text = status;
    }

    private void RebuildRows()
    {
        StopRows.Children.Clear();
        var stops = _session.Current.Stops;

        for (var index = 0; index < stops.Count; index++)
            StopRows.Children.Add(CreateStopRow(stops[index], index, stops.Count));

        AddStopButton.IsEnabled = stops.Count < Gradient.MaxStops;
    }

    private Grid CreateStopRow(ColorStop stop, int index, int count)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("53,*,52,13,30"), ColumnSpacing = 6 };
        var point = stop;
        var synchronizingPicker = false;

        var swatch = new Border
        {
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(ToAvaloniaColor(point.Color)),
            Width = 20,
            Height = 18
        };
        var picker = new ColorPicker
        {
            Color = ToAvaloniaColor(point.Color),
            IsAlphaEnabled = false,
            Content = swatch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(3),
            MinWidth = 0,
            Width = 53,
            Height = 31
        };

        var hex = new TextBox
        {
            Text = point.Color.Hex, MaxLength = 7, FontFamily = FontFamily.Parse("monospace"), MinHeight = 31,
            Padding = new Thickness(7, 3)
        };
        var position = new TextBox
        {
            Text = point.Position.ToString(CultureInfo.InvariantCulture), MaxLength = 3, TextAlignment = TextAlignment.Center,
            MinHeight = 31, Padding = new Thickness(4, 3)
        };
        var unit = new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } };
        var remove = new Button
        {
            Content = "×", IsEnabled = count > Gradient.MinStops, Height = 29, FontSize = 17,
            Padding = new Thickness(5, 1), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "flat" }
        };

        AutomationProperties.SetName(picker, $"Выбрать цвет точки {index + 1}");
        AutomationProperties.SetName(hex, $"HEX точки {index + 1}");
        AutomationProperties.SetName(position, $"Позиция точки {index + 1} в процентах");
        AutomationProperties.SetName(remove, $"Удалить точку {index + 1}");
        ToolTip.SetTip(remove, "Удалить точку");

        var controls = new Control[] { picker, hex, position, unit, remove };
        for (var column = 0; column < controls.Length; column++)
        {
            Grid.SetColumn(controls[column], column);
            row.Children.Add(controls[column]);
        }

        void UpdatePoint(ColorStop edited)
        {
            if (point == edited)
                return;

            var current = _session.Current;
            var previousIndex = FindStop(point);
            if (previousIndex < 0)
                return;

            var updated = current.WithStop(previousIndex, edited);
            if (current.HasSameValues(updated))
                return;

            point = edited;
            _session.Change(updated);

            swatch.Background = new SolidColorBrush(ToAvaloniaColor(point.Color));
            synchronizingPicker = true;
            picker.Color = ToAvaloniaColor(point.Color);
            synchronizingPicker = false;

            if (FindStop(point) != previousIndex)
                Dispatcher.UIThread.Post(RebuildRows);
        }

        OnCommit(hex, () =>
        {
            if (RgbColor.TryParse(hex.Text, out var color))
                UpdatePoint(point with { Color = color });
            else
                Status.Text = "Введите цвет в формате #RRGGBB.";

            hex.Text = point.Color.Hex;
        });

        OnCommit(position, () =>
        {
            if (TryNumber(position.Text, 100, out var value))
                UpdatePoint(point with { Position = value });
            else
                Status.Text = "Введите позицию от 0 до 100%.";

            position.Text = point.Position.ToString(CultureInfo.InvariantCulture);
        });

        picker.ColorChanged += (_, args) =>
        {
            if (synchronizingPicker)
                return;

            UpdatePoint(point with { Color = new RgbColor(args.NewColor.R, args.NewColor.G, args.NewColor.B) });
            hex.Text = point.Color.Hex;
        };

        remove.Click += (_, _) =>
        {
            var removeIndex = FindStop(point);
            if (removeIndex >= 0 && _session.Current.Stops.Count > Gradient.MinStops)
                SetGradient(_session.Current.RemoveStop(removeIndex));
        };

        return row;
    }

    private int FindStop(ColorStop point)
    {
        var stops = _session.Current.Stops;
        for (var index = 0; index < stops.Count; index++)
        {
            if (ReferenceEquals(stops[index], point))
                return index;
        }
        return -1;
    }

    private static void OnCommit(TextBox input, Action commit)
    {
        input.LostFocus += (_, _) => commit();
        input.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter)
                return;

            commit();
            args.Handled = true;
        };
    }

    private static bool TryNumber(string? text, int max, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= max;

    private static Color ToAvaloniaColor(RgbColor color) => Color.FromRgb(color.Red, color.Green, color.Blue);

    private void ResetClicked(object? sender, RoutedEventArgs args) =>
        SetGradient(GradientPresets.Default, "Восстановлен начальный градиент");

    private void AddStopClicked(object? sender, RoutedEventArgs args)
    {
        if (_session.Current.Stops.Count < Gradient.MaxStops)
            SetGradient(_session.Current.AddStop(), "Цветовая точка добавлена");
    }

    private async void PhoneClicked(object? sender, RoutedEventArgs args) => await SwitchPreviewAsync(PreviewMode.Phone);

    private async void CanvasClicked(object? sender, RoutedEventArgs args) => await SwitchPreviewAsync(PreviewMode.Canvas);

    private async Task SwitchPreviewAsync(PreviewMode preview)
    {
        if (_preferences.Preview == preview)
            return;

        _preferences = _preferences with { Preview = preview };
        await ApplyAndSavePreferencesAsync();
    }

    private async void ThemeChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (!_ready || ThemeBox.SelectedIndex < 0)
            return;

        _preferences = _preferences with { Theme = (ThemeChoice)ThemeBox.SelectedIndex };
        await ApplyAndSavePreferencesAsync();
    }

    private void ApplyPreferences()
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = _preferences.Variant;

        var isPhone = _preferences.Preview == PreviewMode.Phone;
        PhonePreview.IsVisible = isPhone;
        CanvasGradient.IsVisible = !isPhone;
        PhoneMode.Classes.Set("selected", isPhone);
        CanvasMode.Classes.Set("selected", !isPhone);
    }

    private async Task ApplyAndSavePreferencesAsync()
    {
        ApplyPreferences();
        await _settingsGate.WaitAsync();
        try
        {
            await _preferences.SaveAsync();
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

    private async void OpenClicked(object? sender, RoutedEventArgs args) => await OpenAsync();
    private async void SaveClicked(object? sender, RoutedEventArgs args) => await SaveAsync();
    private async void SaveAsClicked(object? sender, RoutedEventArgs args) => await SaveAsync(saveAs: true);
    private async void ExportClicked(object? sender, RoutedEventArgs args) => await ShowExportAsync();
    private async void HelpClicked(object? sender, RoutedEventArgs args) => await Dialogs.ShowHelpAsync(this);

    private async Task OpenAsync()
    {
        if (_fileOperation)
            return;

        CommitFocusedInput();
        _fileOperation = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Открыть градиент",
                FileTypeFilter = [GradientFileType]
            });
            if (files.Count == 0)
                return;

            var path = files[0].TryGetLocalPath();
            if (path is null)
            {
                Status.Text = "Выберите локальный файл.";
                return;
            }

            if (!await ResolveUnsavedAsync())
                return;

            var gradient = await GradientFile.LoadAsync(path);
            _session.Open(gradient, path);
            RebuildRows();
            Status.Text = $"Открыт файл «{Path.GetFileName(path)}»";
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            Status.Text = "Файл градиента не открыт.";
            await Dialogs.ShowMessageAsync(this, "Не удалось открыть градиент", error.Message);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task SaveAsync(bool saveAs = false)
    {
        if (_fileOperation)
            return;

        CommitFocusedInput();
        _fileOperation = true;
        try
        {
            await WriteGradientAsync(saveAs);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task<bool> WriteGradientAsync(bool saveAs)
    {
        try
        {
            var path = saveAs ? null : _session.FilePath;
            if (path is null)
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Сохранить градиент",
                    SuggestedFileName = _session.FilePath is { } existing ? Path.GetFileName(existing) : "gradient.spektr.json",
                    DefaultExtension = "json",
                    FileTypeChoices = [GradientFileType],
                    ShowOverwritePrompt = true
                });
                if (file is null)
                    return false;

                path = file.TryGetLocalPath();
                if (path is null)
                {
                    Status.Text = "Для сохранения выберите локальную папку.";
                    return false;
                }
            }

            var snapshot = _session.Current;
            await GradientFile.SaveAsync(path, snapshot);
            _session.MarkSaved(snapshot, path);
            Status.Text = $"Сохранено в «{Path.GetFileName(path)}»";
            return true;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            Status.Text = "Состояние не сохранено.";
            await Dialogs.ShowMessageAsync(this, "Не удалось сохранить градиент", error.Message);
            return false;
        }
    }

    private void CommitFocusedInput()
    {
        if (FocusManager?.GetFocusedElement() is TextBox)
            FocusManager.ClearFocus();
    }

    private async Task<bool> ResolveUnsavedAsync()
    {
        if (!_session.IsDirty)
            return true;

        var decision = await Dialogs.AskSaveAsync(this);
        return decision == SaveDecision.Discard || decision == SaveDecision.Save && await WriteGradientAsync(saveAs: false);
    }

    private async void ClosingRequested(object? sender, WindowClosingEventArgs args)
    {
        if (_allowClose)
            return;

        CommitFocusedInput();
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

    private async Task ShowExportAsync()
    {
        if (_fileOperation)
            return;

        CommitFocusedInput();
        await Dialogs.ShowExportAsync(this, _session.Current);
    }

    private async void OnShortcut(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.F1 && args.KeyModifiers == KeyModifiers.None)
        {
            args.Handled = true;
            await Dialogs.ShowHelpAsync(this);
            return;
        }

        var ctrl = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (args.KeyModifiers == (ctrl | KeyModifiers.Shift) && args.Key == Key.S)
        {
            args.Handled = true;
            await SaveAsync(saveAs: true);
        }
        else if (args.KeyModifiers == ctrl)
        {
            switch (args.Key)
            {
                case Key.O:
                    args.Handled = true;
                    await OpenAsync();
                    break;
                case Key.S:
                    args.Handled = true;
                    await SaveAsync();
                    break;
                case Key.E:
                    args.Handled = true;
                    await ShowExportAsync();
                    break;
            }
        }
    }

    internal static bool IsFileProblem(Exception error) =>
        error is IOException or UnauthorizedAccessException or FormatException or JsonException or ArgumentException;
}
