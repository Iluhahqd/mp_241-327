using AutoPulse.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AutoPulse.Desktop;

public sealed class SpendingChart : Control
{
    private (DateOnly Date, decimal Total)[] _series = [];
    private Action<string>? _show;
    private int _index;
    private bool _light;

    public void SetData((DateOnly Date, decimal Amount)[] daily, bool light, Action<string> show)
    {
        decimal sum = 0;
        _series = daily.Select(day => (day.Date, sum += day.Amount)).ToArray();
        _light = light;
        _show = show;
        Select(daily.Length - 1);
    }

    private void Select(int index)
    {
        if (index < 0 || index >= _series.Length) return;
        _index = index;
        var point = _series[index];
        _show?.Invoke($"{point.Date:dd.MM}  ·  {Labels.Money(point.Total)}");
        InvalidateVisual();
    }

    private double X(int index)
    {
        int day = _series[index].Date.DayNumber - _series[0].Date.DayNumber;
        int duration = _series[^1].Date.DayNumber - _series[0].Date.DayNumber;
        return 7 + (Bounds.Width - 14) * day / duration;
    }

    private Point Position(int index) => new(X(index),
        7 + (Bounds.Height - 14) * (1 - (double)(_series[index].Total / _series[^1].Total)));

    public override void Render(DrawingContext context)
    {
        if (_series.Length < 2) return;
        var color = Color.Parse(_light ? "#007DA6" : "#57D5FF");
        var brush = new SolidColorBrush(color);
        var line = new Pen(brush, 2.4);
        var guide = new Pen(new SolidColorBrush(color, .17), 1);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        for (int j = 0; j <= 4; j++)
        {
            double y = 7 + (Bounds.Height - 14) * j / 4;
            context.DrawLine(guide, new Point(7, y), new Point(Bounds.Width - 7, y));
        }
        var fill = new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(color, 0), new GradientStop(Colors.Transparent, 1) },
            Opacity = .22
        };
        var area = new StreamGeometry();
        using (var path = area.Open())
        {
            path.BeginFigure(new Point(7, Bounds.Height), true);
            for (int i = 0; i < _series.Length; i++) path.LineTo(Position(i));
            path.LineTo(new Point(Bounds.Width - 7, Bounds.Height));
            path.EndFigure(true);
        }
        context.DrawGeometry(fill, null, area);
        for (int i = 0; i < _series.Length; i++)
        {
            if (i > 0) context.DrawLine(line, Position(i - 1), Position(i));
            if (_series.Length < 35) context.DrawEllipse(brush, null, Position(i), 3, 3);
        }
        var selected = Position(_index);
        context.DrawLine(guide, selected, new Point(selected.X, Bounds.Height));
        context.DrawEllipse(brush, new Pen(_light ? Brushes.White : Brushes.Black, 1.5), selected, 5, 5);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var x = e.GetPosition(this).X;
        if (_series.Length >= 2)
            Select(Enumerable.Range(0, _series.Length).MinBy(i => Math.Abs(X(i) - x)));
    }

    protected override void OnPointerExited(PointerEventArgs e) => Select(_series.Length - 1);
}
