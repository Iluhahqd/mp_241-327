using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Spektr.Core;

namespace Spektr.Desktop;

public partial class MainWindow
{
    private async void EditPoint(int index)
    {
        SelectStop(index);
        var g = _session.Current;
        var colors = await Dialogs.ColorAsync(this, g.Stops[index].Color, _collection);
        if (colors is { Length: > 0 })
        {
            foreach (var color in colors) _collection.Remember(color);
            SetGradient(colors.Length == 1 ? g.WithStop(index, g.Stops[index] with { Color = colors[0] }) :
                g.WithPalette(colors), colors.Length == 1 ? "Цвет изменён" : "Гармония применена");
        }
        ScheduleSave();
    }
}

internal static partial class Dialogs
{
    private static Button Chip(RgbColor color, int width = 37)
    {
        var chip = new Button
        {
            Background = new SolidColorBrush(Color.FromUInt32((uint)color.Argb)), Width = width,
            Height = 32, Margin = new Thickness(2), CornerRadius = new CornerRadius(7)
        };
        ToolTip.SetTip(chip, color.Hex);
        return chip;
    }

    private static ComboBox Choices(string[] names, int index = 0) => new()
    {
        ItemsSource = names, SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static TextBox Field(string value, int width) => new()
    {
        Text = value, Width = width, Padding = new Thickness(5), TextAlignment = TextAlignment.Center
    };

    public static Task<RgbColor[]?> ColorAsync(Window owner, RgbColor value, CollectionData library)
    {
        var body = new StackPanel { Spacing = 10 };
        var dialog = Panel(owner, "Цвет точки", 460, library.Recent.Count + library.Colors.Count > 0 ? 796 : 678, body);
        var view = new ColorPlane();
        var hex = Field(value.Hex, 106);
        var preview = new Border { Width = 39, Height = 32, CornerRadius = new(7) };
        var star = Action("♡");
        var copy = Action("Копировать");
        var paste = Action("Вставить");
        var message = Paragraph("");
        message.Classes.Add("muted");
        var model = Choices(["RGB", "HSV", "HSL"]);
        model.Width = 86;
        var channels = new StackPanel { Margin = new Thickness(6, 0, 0, 0), Orientation = Orientation.Horizontal, Spacing = 5 };
        var components = new[] { Field("", 58), Field("", 58), Field("", 58) };
        var labels = components.Select(_ => new TextBlock { Classes = { "label" } }).ToArray();
        for (int i = 0; i < 3; i++)
            channels.Children.Add(new StackPanel { Children = { labels[i], components[i] } });
        var opacity = new Slider { Maximum = 255, TickFrequency = 1, IsSnapToTickEnabled = true };
        var alpha = Field("", 58);
        var opacityRow = new Grid { ColumnDefinitions = new("80,*,65") };
        opacityRow.Children.Add(new TextBlock { Text = "Альфа", Classes = { "label" } });
        Grid.SetColumn(opacity, 1);
        Grid.SetColumn(alpha, 2);
        opacityRow.Children.Add(opacity);
        opacityRow.Children.Add(alpha);
        var harmony = Choices(["Комплементарная", "Аналогичная", "Триада", "Монохромная", "Тетрада"]);
        var samples = new WrapPanel();
        var favorites = new WrapPanel();
        var recent = new WrapPanel();
        var apply = Action("Выбрать цвет", true);
        var use = Action("Вся палитра");
        bool syncing = false;

        void Swatches(WrapPanel panel, IEnumerable<RgbColor> colors)
        {
            panel.Children.Clear();
            foreach (var color in colors)
            {
                var button = Chip(color);
                button.Click += (_, _) => SetColor(color);
                panel.Children.Add(button);
            }
        }

        void UpdateStar()
        {
            bool liked = library.Colors.Contains(value.Hex);
            star.Content = liked ? "♥" : "♡";
            ToolTip.SetTip(star, liked ? "Убрать из избранного" : "В избранное");
        }

        RgbColor[] Palette() => value.Palette((Harmony)harmony.SelectedIndex);

        void SetColor(RgbColor color)
        {
            if (syncing) return;
            syncing = true;
            value = color;
            message.Text = "";
            view.Set(value);
            preview.Background = new SolidColorBrush(Color.FromUInt32((uint)value.Argb));
            hex.Text = value.Hex;
            alpha.Text = value.Alpha.ToString();
            opacity.Value = value.Alpha;
            var hsv = value.Hsv();
            var hsl = value.Hsl();
            double[] values = model.SelectedIndex switch
            {
                1 => [hsv.H, hsv.S * 100, hsv.V * 100],
                2 => [hsl.H, hsl.S * 100, hsl.L * 100],
                _ => [value.Red, value.Green, value.Blue]
            };
            for (int i = 0; i < 3; i++)
            {
                labels[i].Text = $"{model.SelectedItem}"[i] + (model.SelectedIndex == 0 ? "" : i == 0 ? " °" : " %");
                components[i].Text = values[i].ToString("0.##", CultureInfo.InvariantCulture);
            }
            UpdateStar();
            Swatches(samples, Palette());
            syncing = false;
        }

        void Validate(TextBox field, Func<bool> commit)
        {
            string? start = null;
            field.GotFocus += (_, _) => start = field.Text;
            void Apply()
            {
                if (field.Text == start || syncing) return;
                if (!commit())
                {
                    SetColor(value);
                    message.Text = "Проверьте диапазон или код #RRGGBB / #RRGGBBAA.";
                }
                start = field.Text;
            }
            field.LostFocus += (_, _) => Apply();
            field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Apply(); e.Handled = true; } };
        }
        bool FromHex(string? input)
        {
            if (!RgbColor.TryParseHex(input, out var color)) return false;
            SetColor(color);
            return true;
        }
        Validate(hex, () => FromHex(hex.Text));
        Validate(alpha, () =>
        {
            if (!byte.TryParse(alpha.Text, out var a)) return false;
            SetColor(value with { Alpha = a });
            return true;
        });
        foreach (var field in components)
            Validate(field, () =>
            {
                double[] numbers = new double[3];
                for (int i = 0; i < 3; i++)
                {
                    if (!double.TryParse(components[i].Text?.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out numbers[i]) || numbers[i] < 0 ||
                        numbers[i] > (model.SelectedIndex == 0 ? 255 : i == 0 ? 360 : 100)) return false;
                }
                var (x, y, z) = (numbers[0], numbers[1], numbers[2]);
                SetColor(model.SelectedIndex switch
                {
                    1 => ColorSpace.FromHsv(x, y / 100, z / 100, value.Alpha),
                    2 => ColorSpace.FromHsl(x, y / 100, z / 100, value.Alpha),
                    _ => new((byte)Math.Round(x), (byte)Math.Round(y), (byte)Math.Round(z), value.Alpha)
                });
                return true;
            });
        opacity.ValueChanged += (_, _) => SetColor(value with { Alpha = (byte)opacity.Value });
        model.SelectionChanged += (_, _) => SetColor(value);
        view.Picked += color => SetColor(color with { Alpha = value.Alpha });
        harmony.SelectionChanged += (_, _) => Swatches(samples, Palette());
        apply.Click += (_, _) => dialog.Close(new[] { value });
        use.Click += (_, _) => dialog.Close(Palette());
        star.Click += (_, _) =>
        {
            if (!library.Colors.Remove(value.Hex)) library.Colors.Insert(0, value.Hex);
            UpdateStar();
            Swatches(favorites, library.Colors.Select(RgbColor.Parse));
        };
        copy.Click += async (_, _) =>
        {
            try { await dialog.Clipboard!.SetTextAsync(value.Hex); message.Text = "HEX скопирован"; }
            catch (Exception e) { message.Text = e.Message; }
        };
        paste.Click += async (_, _) =>
        {
            try { if (!FromHex(await dialog.Clipboard!.TryGetTextAsync())) message.Text = "В буфере нужен HEX-код."; }
            catch (Exception e) { message.Text = e.Message; }
        };
        Swatches(recent, library.Recent.Select(RgbColor.Parse));
        Swatches(favorites, library.Colors.Select(RgbColor.Parse));
        SetColor(value);
        body.Children.Add(view);
        var values = new WrapPanel();
        foreach (var control in new Control[] { preview, hex, star, copy, paste })
        {
            control.Margin = new Thickness(0, 0, 6, 2);
            values.Children.Add(control);
        }
        body.Children.Add(values);
        body.Children.Add(new WrapPanel { Children = { model, channels } });
        body.Children.Add(opacityRow);
        body.Children.Add(Heading("Гармония"));
        body.Children.Add(harmony);
        body.Children.Add(samples);
        body.Children.Add(message);
        body.Children.Add(Actions(use, apply));
        var favoriteTitle = Paragraph("Избранные цвета");
        favoriteTitle.IsVisible = favorites.Children.Count > 0;
        star.Click += (_, _) => favoriteTitle.IsVisible = favorites.Children.Count > 0;
        body.Children.Add(favoriteTitle);
        body.Children.Add(favorites);
        if (recent.Children.Count > 0)
        {
            body.Children.Add(Paragraph("Недавние"));
            body.Children.Add(recent);
        }
        return dialog.ShowDialog<RgbColor[]?>(owner);
    }
}
