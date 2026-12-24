using System.Numerics;
using System.Runtime.InteropServices;
using AutoPulse.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AutoPulse.Desktop.Studio;

public sealed class CarView : Control
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Dictionary<string, float> _openings = [];
    private readonly HashSet<string> _opened = [];
    private Dictionary<string, Vector3> _marks = [];
    private View _view = View.Home, _goal = View.Home;
    private Vector3 _paint, _rims;
    private CarModel? _car;
    private StudioRenderer? _renderer;
    private WriteableBitmap? _frame;
    private Point _down, _previous;
    private bool _drag, _pan, _moved, _light, _dirty = true;
    private string? _selected, _hover;
    private float _speed;
    private ulong _lastMotion;

    internal BodyStyle? Body => _car?.Style;
    internal bool HasPart(string key) => _car?.Centers.ContainsKey(key) == true;
    public event Action<string?>? Pick;
    public event Action<string?>? Hover;
    public CarView()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        _timer.Tick += (_, _) => Animate();
    }

    public static Vector3 Rgb(string hex)
    {
        var color = Color.Parse(hex);
        return new Vector3(color.R, color.G, color.B);
    }

    public void Configure(BodyStyle style, string paint, string rims, bool light, Dictionary<string, Vector3> marks,
        RimDesign design = RimDesign.Factory)
    {
        var changed = _car?.Style != style;
        _car = CarModel.Load(style, design);
        if (changed)
        {
            _openings.Clear();
            Reset();
            _view = _goal;
        }
        (_paint, _rims, _light, _marks) = (Rgb(paint), Rgb(rims), light, marks);
        Redraw();
    }

    public void Reset()
    {
        SetHover(null);
        _opened.Clear();
        _selected = null;
        Preset(0);
    }

    public void Preset(int index)
    {
        SetHover(null);
        _speed = 0;
        _goal = index switch
        {
            1 => new(MathF.PI / 2, .13f, 1.08f, new(0, .72f, 0)),
            2 => new(-MathF.PI / 2, .13f, 1.08f, new(0, .72f, 0)),
            3 => new(0, .065f, 1, new(0, .68f, 0)),
            4 => new(0, 1.568f, .95f, Vector3.Zero),
            5 => _car?.Driver ?? View.Home,
            _ => _opened.Count > 0 ? View.WithOpenPanels(.72f) : View.Home
        };
        if (_car?.Style == BodyStyle.Crossover && !_goal.Inside)
            _goal = _goal with { Zoom = _goal.Zoom * .92f, Target = _goal.Target + Vector3.UnitY * .09f };
        if (_view.Inside != _goal.Inside || !IsLoaded) _view = _goal;
        if (_view == _goal && _openings.Count == 0) Redraw();
        else Start();
    }

    public bool Opened(string key) => _opened.Contains(key);

    public void Toggle(string key)
    {
        if (!_opened.Remove(key))
        {
            _opened.Add(key);
            // Для открытой панели оставляем место над крышей и со стороны петель.
            float yaw = key switch
            {
                "hood" => .92f,
                "trunk" => -.94f,
                _ => key.EndsWith('L') ? -.42f : MathF.PI + .42f
            };
            _goal = View.WithOpenPanels(yaw);
            if (_view.Inside) _view = _goal;
        }
        Start();
    }

    public void Select(string? key, bool focus = true)
    {
        if (focus) SetHover(null);
        _selected = key;
        Redraw();
        if (!focus || _car is null || key is null) return;
        if (!_car.Centers.TryGetValue(key, out var center)) return;
        if (Parts.Get(key).InCabin)
        {
            Preset(5);
            _goal = _goal with { Yaw = key switch
            {
                "trimL" => 3, "trimR" => -.19f, "seats" => 1.46f, "console" => -.94f,
                "seatR" => .25f, "seatL" => 2.89f, "insideMirror" => -.97f, _ => -1.57f
            }, Pitch = key switch
            {
                "console" or "floor" => .85f, "insideMirror" => -.16f, "seatR" or "seatL" => .44f,
                _ => _goal.Pitch
            }};
            if (key is "seatR" or "seatL" or "seats")
                _goal = _goal with { Target = _goal.Target with { Z = key == "seatL" ? .33f : key == "seatR" ? -.33f : 0 } };
        }
        else
        {
            bool underHood = key is "engine" or "frunk" or "serviceBay";
            if (underHood && !Opened("hood")) Toggle("hood");
            if (key == "cargo" && !Opened("trunk")) Toggle("trunk");
            var yaw = key.EndsWith('R') ? MathF.PI : 0;
            if (Math.Abs(center.Z) < .4f) yaw = center.X > 0 ? 1.38f : -1.38f;
            else if (Math.Abs(center.X) > 1.8f) yaw += Math.Sign(center.X) * (key.EndsWith('R') ? -1 : 1) * .95f;
            var pitch = underHood || key is "roof" or "hood" or "trunk" ? .9f : .18f;
            if (key == "cargo") pitch = .38f;
            float zoom = key is "roof" or "hood" or "trunk" ? 1.13f : 1.64f;
            _goal = new(yaw, pitch, zoom, center);
            if (_view.Inside) _view = View.Home;
        }
        _speed = 0;
        Start();
    }

    private void Start()
    {
        if (!_timer.IsEnabled) _timer.Start();
        Redraw();
    }

    private void Animate()
    {
        if (!this.IsEffectivelyVisible) { _timer.Stop(); return; }
        bool busy = _drag && _moved;
        if (!_drag)
        {
            _goal = _goal with { Yaw = _goal.Yaw + _speed };
            _speed *= .87f;
        }
        float turn = MathF.IEEERemainder(_goal.Yaw - _view.Yaw, 2 * MathF.PI);
        if (Math.Abs(turn) + (_drag ? 0 : Math.Abs(_speed)) + Math.Abs(_goal.Zoom - _view.Zoom)
            + Math.Abs(_goal.Pitch - _view.Pitch) + Vector3.Distance(_goal.Target, _view.Target) > .002f)
        {
            busy = true;
            _view = new(_view.Yaw + turn * .22f, float.Lerp(_view.Pitch, _goal.Pitch, .22f),
                float.Lerp(_view.Zoom, _goal.Zoom, .22f), Vector3.Lerp(_view.Target, _goal.Target, .22f), _goal.Inside);
        }
        else _view = _goal;

        foreach (var key in _opened.Union(_openings.Keys).ToArray())
        {
            float target = _opened.Contains(key) ? 1 : 0;
            var value = float.Lerp(_openings.GetValueOrDefault(key), target, .18f);
            if (Math.Abs(value - target) > .002f) busy = true;
            else value = target;
            if (value == 0) _openings.Remove(key);
            else _openings[key] = value;
        }
        if (!busy) _timer.Stop();
        Redraw();
    }

    private void Redraw()
    {
        _dirty = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_car is null || Bounds.Width < 2 || Bounds.Height < 2) return;
        bool detail = !_timer.IsEnabled;
        double ratio = Math.Min(detail ? 1.85 : 1, Math.Sqrt((detail ? 2_000_000 : 540_000) / (Bounds.Width * Bounds.Height)));
        int width = Math.Max(1, (int)(Bounds.Width * ratio)), height = Math.Max(1, (int)(Bounds.Height * ratio));
        if (_renderer is null || _frame is null || width != _renderer.Width || height != _renderer.Height)
        {
            _renderer = new StudioRenderer(width, height);
            _frame?.Dispose();
            _frame = new WriteableBitmap(new PixelSize(width, height), new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            _dirty = true;
        }
        if (_dirty)
        {
            _renderer.Draw(_car, _view, _paint, _rims, _openings, _marks, _selected, _hover, _light, detail);
            using var frame = _frame.Lock();
            for (int row = 0; row < height; row++)
                Marshal.Copy(_renderer.Pixels, row * width, frame.Address + row * frame.RowBytes, width);
            _dirty = false;
        }
        context.DrawImage(_frame, new Rect(Bounds.Size));
    }

    private string? Hit(Point point) => _renderer?.Hit((int)(point.X * _renderer.Width / Bounds.Width),
        (int)(point.Y * _renderer.Height / Bounds.Height));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _down = _previous = e.GetPosition(this);
        _pan = e.GetCurrentPoint(this).Properties.IsRightButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _drag = true;
        _moved = false;
        _speed = 0;
        _goal = _view;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var point = e.GetPosition(this);
        if (!_drag)
        {
            SetHover(Hit(point));
            return;
        }
        if (!_moved && ((Avalonia.Vector)(point - _down)).Length < 4) return;
        _moved = true;
        var delta = point - _previous;
        _previous = point;
        _lastMotion = e.Timestamp;
        SetHover(null);
        if (_pan)
        {
            var offset = _view.Up * (float)delta.Y - _view.Right * (float)delta.X;
            _goal = _view with { Target = _view.Target + offset * (_view.Inside ? .001f : .009f) / _view.Zoom };
        }
        else
        {
            _speed = (float)delta.X * .007f;
            _goal = _view with { Yaw = _view.Yaw + _speed, Pitch = Math.Clamp(_view.Pitch + (float)delta.Y * .008f,
                _view.Inside ? -1.5f : -.07f, 1.569f) };
        }
        _view = _goal;
        Start();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.Timestamp > _lastMotion + 80) _speed = 0;
        var pick = _drag && !_pan && !_moved;
        _drag = false;
        e.Pointer.Capture(null);
        if (pick) Pick?.Invoke(Hit(e.GetPosition(this)));
        else Start();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _drag = false;
    protected override void OnPointerExited(PointerEventArgs e) => SetHover(null);

    private void SetHover(string? key)
    {
        if (_hover == key) return;
        _hover = key;
        Hover?.Invoke(key);
        Redraw();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        _goal = _goal with { Zoom = Math.Clamp(_goal.Zoom * MathF.Pow(1.13f, (float)e.Delta.Y), .45f, 4.2f) };
        Start();
        e.Handled = true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        _frame?.Dispose();
        _frame = null;
        _renderer = null;
        base.OnDetachedFromVisualTree(e);
    }
}
