using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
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
    private bool _draggingAngle;
    private bool _dragChanged;
    private bool _fileOperation;
    private bool _allowClose;
    private bool _confirmingClose;

    public MainWindow()
    {
        InitializeComponent();

        ThemeBox.SelectedIndex = (int)_preferences.Theme;
        ApplyPreferences();

        _session.Changed += (_, _) => RefreshPreview();
        var russian = CultureInfo.GetCultureInfo("ru-RU");
        var date = DateTime.Today.ToString("dddd, d MMMM", russian);
        SampleDate.Text = char.ToUpper(date[0], russian) + date[1..];
        Probe.ValueChanged += (_, _) => UpdateSample();
        AngleSlider.AddHandler(PointerPressedEvent, (_, _) =>
        {
            _draggingAngle = true;
            _dragChanged = false;
        }, RoutingStrategies.Tunnel);
        AngleSlider.AddHandler(PointerReleasedEvent, (_, _) => _draggingAngle = false, RoutingStrategies.Tunnel);
        AngleSlider.AddHandler(KeyDownEvent, (_, _) => _draggingAngle = false, RoutingStrategies.Tunnel);
        AngleSlider.ValueChanged += (_, args) =>
        {
            if (_synchronizingAngle)
                return;

            _session.Change(_session.Current.WithAngle((int)args.NewValue), _draggingAngle && _dragChanged);
            _dragChanged = true;
        };
        OnCommit(AngleInput, CommitAngle);

        CreatePalettes();
        RefreshPreview();
        RebuildRows();
        Status.Text = "Выберите палитру или нажмите на цвет в настройках.";

        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        Closing += ClosingRequested;
        _ready = true;
    }

    private void RefreshPreview()
    {
        var gradient = _session.Current;
        UndoButton.IsEnabled = _session.CanUndo;
        RedoButton.IsEnabled = _session.CanRedo;
        UpdateSample();
        PhoneGradient.Gradient = CanvasGradient.Gradient = RampGradient.Gradient = ProbeStrip.Gradient = gradient;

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

    private void UpdateSample()
    {
        var position = (int)Probe.Value;
        var sample = new ColorSample(_session.Current.ColorAt(position));
        SamplePosition.Text = $"{position}%";
        SampleSwatch.Background = new SolidColorBrush(ToAvaloniaColor(sample.Color));
        SampleLetters.Foreground = sample.PreferBlack ? Brushes.Black : Brushes.White;
        CopySample.Content = $"{sample.Color.Hex}  ·  Копировать";
        var textColor = sample.PreferBlack ? "Чёрный" : "Белый";
        SampleContrast.Text = $"{textColor} текст · {sample.BestContrast:F2}:1";
        ToolTip.SetTip(SampleSwatch, $"RGB ({sample.Color.Red}, {sample.Color.Green}, {sample.Color.Blue})");
    }

    private async void CopySampleClicked(object? sender, RoutedEventArgs args)
    {
        var hex = _session.Current.ColorAt((int)Probe.Value).Hex;
        try
        {
            if (Clipboard is null)
                throw new InvalidOperationException();
            await Clipboard.SetTextAsync(hex);
            Status.Text = $"Скопирован цвет {hex}";
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or NotSupportedException)
        {
            Status.Text = $"Буфер обмена недоступен. Цвет {hex}";
        }
    }

    private void UndoClicked(object? sender, RoutedEventArgs args) => RestoreEdit(undo: true);
    private void RedoClicked(object? sender, RoutedEventArgs args) => RestoreEdit(undo: false);

    private void RestoreEdit(bool undo)
    {
        CommitFocusedInput();
        if (undo ? !_session.CanUndo : !_session.CanRedo)
            return;

        if (undo)
            _session.Undo();
        else
            _session.Redo();
        RebuildRows();
        Status.Text = undo ? "Изменение отменено" : "Изменение возвращено";
    }

    private void ReverseClicked(object? sender, RoutedEventArgs args) =>
        SetGradient(_session.Current.Reverse(), "Порядок цветов изменён");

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
                case Key.Z:
                case Key.Y:
                    if (FocusManager?.GetFocusedElement() is TextBox)
                        return;
                    args.Handled = true;
                    RestoreEdit(args.Key == Key.Z);
                    break;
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
}
