using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Spektr.Core;

namespace Spektr.Desktop;

public partial class MainWindow
{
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
}
