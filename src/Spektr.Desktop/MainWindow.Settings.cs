using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Spektr.Core;

namespace Spektr.Desktop;

public partial class MainWindow
{
    private readonly List<Action> _refreshShape = [], _refreshMotion = [];
    private GradientKind? _displayed;
    private bool _sync;
    private readonly DispatcherTimer _timer = new();
    private readonly Stopwatch _watch = new();
    private double _seconds;
    private int _cycles;
    private bool _guides = true;
    private bool _playing => _timer.IsEnabled;
    private Motion Motion => _session.Current.Motion;

    private void InitPlayback()
    {
        PlayButton.Click += (_, _) => TogglePlay();
        StopButton.Click += (_, _) => StopPlayback();
        HomeButton.Click += (_, _) => Seek(0);
        Timeline.ValueChanged += (_, e) =>
        {
            if (!_sync) Seek(e.NewValue);
        };
        _timer.Tick += (_, _) =>
        {
            var t = _seconds + _watch.Elapsed.TotalSeconds;
            var cycle = Motion.CycleSeconds;
            _cycles += (int)(t / cycle);
            if (Motion.Loops > 0 && _cycles >= Motion.Loops) StopPlayback();
            else Seek(t % cycle);
        };
        Closed += (_, _) => { _timer.Stop(); _autosave.Stop(); };
        UpdatePlayButton();
    }

    private void UpdatePlayButton() => SetIcon(PlayButton, _playing ? "Пауза" : "Воспроизвести",
        _playing ? "M8 5V19M16 5V19" : "M6 4L20 12L6 20Z");

    private void TogglePlay()
    {
        if (_playing) _timer.Stop();
        else _timer.Start();
        Seek(_seconds);
        UpdatePlayButton();
    }

    private void StopPlayback()
    {
        _cycles = 0;
        if (_playing) TogglePlay();
        Seek(0);
    }

    private void Seek(double seconds)
    {
        bool previous = _sync;
        _sync = true;
        _seconds = Math.Clamp(seconds, 0, Motion.CycleSeconds);
        _watch.Restart();
        Timeline.Maximum = Motion.CycleSeconds;
        Timeline.Value = _seconds;
        ClockText.Text = $"{_seconds:0.00} / {Motion.CycleSeconds:0.##} с";
        CanvasGradient.Guides = _guides && !_full;
        CanvasGradient.Seek(_seconds, _playing);
        PhoneGradient.Seek(_seconds, _playing);
        _sync = previous;
    }

    private void ShowMotion(bool motion)
    {
        GeometryPanel.IsVisible = !motion;
        MotionPanel.IsVisible = motion;
        GeometryButton.Classes.Set("selected", !motion);
        MotionButton.Classes.Set("selected", motion);
    }

    private void InitSettings()
    {
        GeometryButton.Click += (_, _) => ShowMotion(false);
        MotionButton.Click += (_, _) => ShowMotion(true);
        ShowMotion(false);
        AnimationType.ItemsSource = new[] { "Вращение", "Орбита центра", "Пульсация", "Движение точек",
            "Смена оттенков", "Волна", "Движение узлов", "Проявление", "Комбинация" };
        AnimationType.SelectionChanged += (_, _) =>
        {
            if (_sync || AnimationType.SelectedIndex < 0) return;
            _session.Change(_session.Current.WithMotion(Motion with { Kind = (MotionKind)AnimationType.SelectedIndex }));
        };
        void Add(string name, double min, double max, double step, Func<Motion, double> read, Func<Motion, double, Motion> set)
            => Setting(true, name, min, max, step, g => read(g.Motion), (g, x) => g.WithMotion(set(g.Motion, x)));
        Add("Скорость ×", .1, 4, .1, m => m.Speed, (m, x) => m with { Speed = x });
        Add("Цикл, с", .5, 120, .1, m => m.Duration, (m, x) => m with { Duration = x });
        Add("Размах, %", 0, 100, 1, m => m.Amplitude * 100, (m, x) => m with { Amplitude = x / 100 });
        Add("Плавность", 0, 100, 1, m => m.Ease * 100, (m, x) => m with { Ease = x / 100 });
        Add("Кадров / с", 1, 60, 1, m => m.Fps, (m, x) => m with { Fps = (int)x });
        Add("Циклов", 0, 100, 1, m => m.Loops, (m, x) => m with { Loops = (int)x });
        MotionSettings.Children.Add(new TextBlock { Text = "0 циклов — бесконечное воспроизведение", FontSize = 12, Classes = { "muted" } });
        Direction(true);
    }

    private void Direction(bool motion)
    {
        var flip = new CheckBox { Content = "Обратное направление", FontSize = 13 };
        flip.IsCheckedChanged += (_, _) =>
        {
            if (_sync) return;
            var g = _session.Current;
            _session.Change(motion ? g.WithMotion(g.Motion with { Backward = flip.IsChecked == true }) :
                g.WithShape(g.Shape with { Inverse = flip.IsChecked == true }));
        };
        (motion ? MotionSettings : Settings).Children.Add(flip);
        (motion ? _refreshMotion : _refreshShape).Add(() => flip.IsChecked = motion ? Motion.Backward : _session.Current.Shape.Inverse);
    }

    private void BuildGeometry(GradientKind kind)
    {
        Settings.Children.Clear();
        _refreshShape.Clear();
        _displayed = kind;
        KindTitle.Text = Kinds[(int)kind];
        AngleRow.IsVisible = kind != GradientKind.Radial && !_session.Current.Shape.Spatial;
        void Add(string name, double min, double max, double step, Func<Shape, double> read, Func<Shape, double, Shape> set)
            => Setting(false, name, min, max, step, g => read(g.Shape), (g, x) => g.WithShape(set(g.Shape, x)));
        if (_session.Current.Shape.Spatial)
        {
            Add("Смешение", 0, 100, 1, s => s.Blending * 100, (s, x) => s with { Blending = x / 100 });
            foreach (bool axis in new[] { true, false })
                Setting(false, axis ? "Узел X, %" : "Узел Y, %", 0, 100, .1,
                    g => (axis ? g.Node(_selected).X : g.Node(_selected).Y) * 100, (g, x) =>
                    {
                        var n = g.Node(_selected);
                        return g.WithStop(_selected, g.Stops[_selected] with { X = axis ? x / 100 : n.X, Y = axis ? n.Y : x / 100 });
                    });
            return;
        }
        Add("Центр X, %", 0, 100, .1, s => s.CenterX * 100, (s, x) => s with { CenterX = x / 100 });
        Add("Центр Y, %", 0, 100, .1, s => s.CenterY * 100, (s, x) => s with { CenterY = x / 100 });
        if (kind is not (GradientKind.Linear or GradientKind.Wave or GradientKind.Conic))
            Add("Радиус, %", 2, 300, 1, s => s.Radius * 100, (s, x) => s with { Radius = x / 100 });
        if (kind != GradientKind.Conic)
            Add("Масштаб", 5, 500, 1, s => 100 * s.Scale, (s, x) => s with { Scale = x / 100 });
        Add("Повторы", 1, 12, 1, s => s.Repeat, (s, x) => s with { Repeat = (int)x });
        if (kind == GradientKind.Spiral)
            Add("Витки", 1, 12, 1, s => s.Turns, (s, x) => s with { Turns = (int)x });
        if (kind == GradientKind.Wave)
        {
            Add("Размах, %", 0, 60, 1, s => s.Amplitude * 100, (s, x) => s with { Amplitude = x / 100 });
            Add("Частота", .1, 16, .1, s => s.Frequency, (s, x) => s with { Frequency = x });
        }
        Direction(false);
    }

    private void Setting(bool motion, string label, double min, double max, double step,
        Func<Gradient, double> read, Func<Gradient, double, Gradient> edit)
    {
        var row = new Grid { ColumnDefinitions = new("82,*,57"), ColumnSpacing = 6 };
        var slider = new Slider { MinHeight = 32, Height = 34, Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true };
        var input = new TextBox { TextAlignment = TextAlignment.Center, Padding = new Thickness(3), MaxLength = 6 };
        row.Children.Add(new TextBlock { Text = label, Classes = { "label" } });
        row.Children.Add(slider);
        row.Children.Add(input);
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(input, 2);
        (motion ? MotionSettings : Settings).Children.Add(row);
        string Display() => read(_session.Current).ToString("0.#", CultureInfo.InvariantCulture);
        (motion ? _refreshMotion : _refreshShape).Add(() =>
        {
            slider.Value = read(_session.Current);
            input.Text = Display();
        });
        bool dragging = false, changed = false;
        slider.AddHandler(PointerPressedEvent, (_, _) => { dragging = true; changed = false; }, RoutingStrategies.Tunnel);
        slider.AddHandler(PointerReleasedEvent, (_, _) => dragging = false, RoutingStrategies.Tunnel);
        void Apply(double value, bool more)
        {
            var g = edit(_session.Current, value);
            if (g.HasSameValues(_session.Current)) return;
            _session.Change(g, more);
            if (!motion && g.Shape.Spatial) RebuildRows();
            changed = true;
        }
        slider.ValueChanged += (_, e) =>
        {
            if (!_sync) Apply(Math.Clamp(Math.Round(e.NewValue / step) * step, min, max), dragging && changed);
        };
        OnCommit(input, () =>
        {
            if (input.Text == Display()) return;
            if (double.TryParse(input.Text?.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double x) && x >= min && x <= max)
                Apply(Math.Clamp(Math.Round(x / step) * step, min, max), false);
            else Status.Text = $"Введите число от {min} до {max}.";
            input.Text = Display();
        });
    }

    private void RefreshSettings()
    {
        _sync = true;
        var g = _session.Current;
        _selected = Math.Clamp(_selected, 0, g.Stops.Count - 1);
        if (_displayed != g.Shape.Kind) BuildGeometry(g.Shape.Kind);
        AnimationType.SelectedIndex = (int)Motion.Kind;
        _timer.Interval = TimeSpan.FromSeconds(1d / Motion.Fps);
        Seek(_seconds);
        foreach (var update in _refreshMotion) update();
        for (int i = 0; i < KindGrid.Children.Count; i++)
            KindGrid.Children[i].Classes.Set("selected", i == (int)g.Shape.Kind);
        SelectStop(_selected);
        _sync = false;
    }

    private void SelectStop(int index)
    {
        bool previous = _sync;
        _sync = true;
        CanvasGradient.Selected = RampGradient.Selected = _selected = index;
        foreach (var update in _refreshShape) update();
        CanvasGradient.InvalidateVisual();
        RampGradient.InvalidateVisual();
        for (int i = 0; i < StopRows.Children.Count; i++)
            ((Grid)StopRows.Children[i]).Children[0].Classes.Set("selected", i == index);
        _sync = previous;
    }
}
