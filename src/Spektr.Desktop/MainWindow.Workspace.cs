using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Spektr.Core;
using PathIconShape = Avalonia.Controls.Shapes.Path;

namespace Spektr.Desktop;

public partial class MainWindow
{
    private int _selected;
    private bool _compact, _full;
    private WindowState _previous;
    private Border? _drawer;
    private double _zoom = 1;
    private static readonly string[] Themes = ["Системная", "Светлая", "Тёмная"];
    internal static readonly string[] Kinds = ["Линейный", "Радиальный", "Зеркальный", "Ромбовидный",
        "Конический", "Спиральный", "Волновой", "Сетчатый", "Многоцентровый"];

    private static void SetIcon(Button button, string hint, string data, string? label = null)
    {
        AutomationProperties.SetName(button, hint);
        ToolTip.SetTip(button, hint);
        var path = new PathIconShape
        {
            Data = Geometry.Parse(data), Width = 24, Height = 24, StrokeThickness = 1.8,
            StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            [!PathIconShape.StrokeProperty] = button[!ForegroundProperty]
        };
        var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        group.Children.Add(new Viewbox { Width = 18, Height = 18, Child = path });
        if (label != null) group.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        button.Content = group;
        button.Padding = new Thickness(label == null ? 7 : 12, 7);
        if (!button.Classes.Contains("primary") && !button.Classes.Contains("secondary")) button.Classes.Set("flat", true);
    }

    private void InitWorkspace()
    {
        SetIcon(OpenButton, "Открыть проект", "M2 19V5H9L12 8H21V11M2 19L5 11H23L20 19Z");
        SetIcon(SaveButton, "Сохранить", "M3 3H16L21 8V21H3Z M7 21V13H17V21 M8 3V8H15V3");
        SetIcon(SaveAsButton, "Сохранить как…", "M11 21H3V3H16L21 8V11 M8 3V8H15V3 M15 18H23 M19 14V22");
        SetIcon(UndoButton, "Отменить", "M8 5L3 10L8 15 M3 10H15A6 6 0 0 1 15 22");
        SetIcon(RedoButton, "Повторить", "M16 5L21 10L16 15 M21 10H9A6 6 0 0 0 9 22");
        SetIcon(HistoryButton, "История изменений", "M3 11A9 9 0 1 1 5 18 M2 5V11H8 M12 7V12L16 15");
        SetIcon(ResetButton, "Вернуть исходную палитру", "M3 6H15L22 12L15 19H3Z M8 9L14 15M14 9L8 15");
        SetIcon(HelpButton, "Справка · F1", "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2 M9 9A3 3 0 1 1 13 12Q12 12 12 14M12 17V17.2");
        SetIcon(ZoomIn, "Приблизить", "M4 12H20M12 4V20");
        SetIcon(ZoomOut, "Отдалить", "M4 12H20");
        SetIcon(GuidesButton, "Показать или скрыть направляющие", "M2 12Q12 -3 22 12Q12 27 2 12Z M12 9A3 3 0 1 0 12 15A3 3 0 1 0 12 9");
        GuidesButton.Classes.Add("selected");
        SetIcon(FullButton, "Полный экран · F11", "M4 9V4H9 M15 4H20V9 M20 15V20H15 M9 20H4V15");
        SetIcon(ExitFull, "Выйти из полноэкранного режима", "M5 5L19 19M5 19L19 5");
        ExitFull.Classes.Add("secondary");
        SetIcon(RandomButton, "Случайная палитра", "M3 6H6Q9 6 12 12T18 18H22 M19 15L22 18L19 21 M3 18H6Q9 18 10 15 M14 9Q15 6 18 6H22 M19 3L22 6L19 9");
        SetIcon(ReverseButton, "Развернуть цвета", "M3 7H21L17 3 M21 17H3L7 21");
        SetIcon(DistributeButton, "Распределить равномерно", "M3 4V20M12 4V20M21 4V20 M6 12H9 M15 12H18");
        SetIcon(DuplicateButton, "Дублировать выбранную точку", "M8 8H21V21H8Z M5 16H3V3H16V5");
        SetIcon(SavePreset, "Сохранить в «Мои»", "M5 21V3H19V21L12 16Z M9 9H15M12 6V12");
        SetIcon(HomeButton, "В начало цикла", "M5 5V19M19 5L9 12L19 19Z");
        SetIcon(StopButton, "Остановить", "M5 5H19V19H5Z");

        FullButton.Click += (_, _) => Fullscreen();
        ExitFull.Click += (_, _) => Fullscreen();
        GuidesButton.Click += (_, _) =>
        {
            _guides = !_guides;
            GuidesButton.Classes.Set("selected", _guides);
            Seek(_seconds);
        };
        Viewport.SizeChanged += (_, _) => ScaleCanvas(_zoom);
        ZoomReset.Click += (_, _) => ScaleCanvas(1);
        ZoomOut.Click += (_, _) => ScaleCanvas(_zoom - .25);
        ZoomIn.Click += (_, _) => ScaleCanvas(_zoom + .25);
        Browse.Click += (_, _) => ArrangeWorkspace(WidthNow, _drawer == Library ? null : Library);
        Inspect.Click += (_, _) => ArrangeWorkspace(WidthNow, _drawer == Inspector ? null : Inspector);
        More.Click += async (_, _) =>
        {
            var actions = new[] { OpenButton, SaveButton, SaveAsButton, UndoButton, RedoButton, HistoryButton, ResetButton, HelpButton };
            var index = await Dialogs.MoreAsync(this, actions, Themes, _preferences.Theme);
            if (index >= actions.Length) ThemeBox.SelectedIndex = index - actions.Length;
            else if (index >= 0 && actions[index].IsEnabled)
                actions[index].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        SizeChanged += (_, e) => ArrangeWorkspace(e.NewSize.Width, _drawer);
        ArrangeWorkspace(Width, null);
        EditSelected.Click += (_, _) => EditPoint(_selected);
        DistributeButton.Click += (_, _) => SetGradient(_session.Current.Distribute(), "Точки распределены равномерно");
        RandomButton.Click += (_, _) => SetGradient(_session.Current.Randomize(Random.Shared), "Новая палитра");
        DuplicateButton.Click += (_, _) =>
        {
            var g = _session.Current;
            if (g.Stops.Count == Gradient.MaxStops) return;
            var point = g.Stops[_selected];
            var n = g.Node(_selected);
            var copy = point with { Position = point.Position > 94 ? point.Position - 5 : point.Position + 5,
                X = n.X > .85 ? n.X - .1 : n.X + .1, Y = n.Y };
            var next = g.WithStops(g.Stops.Append(copy));
            _selected = next.Stops.ToList().FindIndex(s => ReferenceEquals(s, copy));
            SetGradient(next, "Точка продублирована");
        };
        foreach (var surface in new[] { CanvasGradient, RampGradient })
        {
            surface.Pick += SelectStop;
            surface.EditColor += EditPoint;
            surface.AddHandler(PointerPressedEvent, (_, _) =>
            {
                if (_playing || _seconds != 0) StopPlayback();
            }, RoutingStrategies.Tunnel);
            surface.Edit += (g, index, more) =>
            {
                bool changeRows = !g.Stops.SequenceEqual(_session.Current.Stops);
                _selected = index;
                _session.Change(g, more);
                if (changeRows) RebuildRows();
            };
        }
        Inspector.AddHandler(PointerPressedEvent, (_, _) =>
        {
            CanvasGradient.Adjusting = PhoneGradient.Adjusting = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, _) =>
        {
            if (!CanvasGradient.Adjusting) return;
            CanvasGradient.Adjusting = PhoneGradient.Adjusting = false;
            CanvasGradient.InvalidateVisual();
            PhoneGradient.InvalidateVisual();
        }, RoutingStrategies.Tunnel);
        InitGallery();
        InitPlayback();
        InitSettings();
        HistoryButton.Click += async (_, _) =>
        {
            if (await Dialogs.HistoryAsync(this, _session.History) is { } old) SetGradient(old, "Версия из истории");
        };
        PhotoButton.Click += async (_, _) => await ImportPhotoAsync();
    }

    private double WidthNow => Bounds.Width > 0 ? Bounds.Width : Width;

    private void ArrangeWorkspace(double width, Border? drawer)
    {
        bool narrow = width < 1000;
        bool mini = width < 720;
        bool tiny = width < 490;
        _compact = narrow;
        _drawer = narrow && !_full ? drawer : null;
        Nav.IsVisible = narrow && !_full;
        Header.IsVisible = ViewTools.IsVisible = ConsolePanel.IsVisible = Footer.IsVisible = !_full;
        ExitFull.IsVisible = _full;
        FileInfo.IsVisible = width >= 1190;
        ToolScroll.IsVisible = ThemeBox.IsVisible = HelpButton.IsVisible = !narrow;
        Brand.IsVisible = !tiny;
        FootHint.IsVisible = !narrow;
        Editor.Margin = _full ? default : new Thickness(mini ? 8 : 18, 10, mini ? 8 : 18, mini ? 6 : 16);
        Workspace.ColumnDefinitions[0].Width = new GridLength(narrow || _full ? 0 : 236);
        Workspace.ColumnDefinitions[2].Width = new GridLength(narrow || _full ? 0 : 316);
        foreach (var panel in new[] { Library, Inspector })
        {
            panel.IsVisible = !_full && (!narrow || _drawer == panel);
            Grid.SetColumn(panel, narrow ? 1 : panel == Library ? 0 : 2);
            panel.MaxHeight = narrow ? Math.Max(200, Bounds.Height * .62) : double.PositiveInfinity;
            panel.VerticalAlignment = narrow ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
            panel.CornerRadius = narrow ? new CornerRadius(16, 16, 0, 0) : default;
        }
        Browse.Classes.Set("selected", _drawer == Library);
        Inspect.Classes.Set("selected", _drawer == Inspector);
        RampTitle.IsVisible = !tiny;
        SetIcon(PhotoButton, "Градиент из фото", "M3 4H21V20H3Z M3 16L9 10L15 16L18 13L21 16 M15 8H16V9H15Z", tiny ? "Фото" : "Из фото");
        SetIcon(ExportButton, "Экспорт", "M12 3V16M7 8L12 3L17 8 M4 14V21H20V14", "Экспорт");
        bool iconsOnly = tiny || width is >= 1000 and < 1070;
        SetIcon(CanvasMode, "Холст", "M2 4H22V20H2Z", iconsOnly ? null : "Холст");
        SetIcon(PhoneMode, "Телефон", "M6 2H18V22H6ZM11 19H13", iconsOnly ? null : "Телефон");
        SetIcon(AddStopButton, "Добавить точку", "M4 12H20M12 4V20", iconsOnly ? null : "Добавить");
        ScaleCanvas(_zoom);
    }

    private void ScaleCanvas(double zoom)
    {
        _zoom = Math.Clamp(zoom, .25, 4);
        ZoomReset.Content = $"{_zoom * 100:0}%";
        ZoomOut.IsEnabled = _zoom > .25;
        ZoomIn.IsEnabled = _zoom < 4;
        CanvasGradient.Width = Math.Max(1, Viewport.Bounds.Width * (_full ? 1 : _zoom));
        CanvasGradient.Height = Math.Max(1, Viewport.Bounds.Height * (_full ? 1 : _zoom));
        CanvasGradient.Radius = _full ? 0 : 14;
    }

    private void Fullscreen()
    {
        if (!_full) _previous = WindowState;
        _full = !_full;
        WindowState = _full ? WindowState.FullScreen : _previous;
        ArrangeWorkspace(WidthNow, null);
        Seek(_seconds);
    }
}
