using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Spektr.Core;

namespace Spektr.Desktop;

internal sealed class CollectionData
{
    public List<string> Recent { get; init; } = [];
    public List<string> Colors { get; init; } = [];
    public HashSet<string> Hearts { get; init; } = [];
    public Dictionary<Guid, string> Names { get; init; } = [];

    public void Remember(RgbColor value)
    {
        Recent.Remove(value.Hex);
        Recent.Insert(0, value.Hex);
        if (Recent.Count > 12) Recent.RemoveRange(12, Recent.Count - 12);
    }

    public static async Task<CollectionData> LoadAsync(string path)
    {
        if (!File.Exists(path)) return new();
        var data = JsonSerializer.Deserialize<CollectionData>(await File.ReadAllTextAsync(path));
        if (data is not { Recent: not null, Colors: not null, Hearts: not null, Names: not null }) return new();
        data.Recent.RemoveAll(x => !RgbColor.TryParseHex(x, out _));
        data.Colors.RemoveAll(x => !RgbColor.TryParseHex(x, out _));
        return data;
    }
}

public partial class MainWindow
{
    private readonly bool _persist;
    private CollectionData _collection = new();
    private readonly List<GradientPreset> _mine = [];
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private static string Backup => Path.Combine(Preferences.Folder, "last.spektr.json");
    private static string LibraryFile => Path.Combine(Preferences.Folder, "library.json");
    private static string PresetFile(Guid id) => Path.Combine(Preferences.Folder, $"{id:N}.spektr.json");

    private void ScheduleSave()
    {
        if (!_persist || !_ready) return;
        _autosave.Stop();
        _autosave.Start();
    }

    private async Task SaveWorkspaceAsync(bool discard = false)
    {
        _autosave.Stop();
        await _settingsGate.WaitAsync();
        try
        {
            Directory.CreateDirectory(Preferences.Folder);
            await GradientFile.SaveAsync(Backup, discard ? _session.Saved : _session.Current);
            await AtomicFile.WriteTextAsync(LibraryFile, JsonSerializer.Serialize(_collection));
        }
        catch (Exception e) when (IsFileProblem(e)) { Status.Text = $"Ошибка автосохранения. {e.Message}"; }
        finally { _settingsGate.Release(); }
    }

    private async Task RestoreWorkspaceAsync()
    {
        try
        {
            if (File.Exists(Backup))
            {
                var g = await GradientFile.LoadAsync(Backup);
                if (!_session.IsDirty && _session.FilePath == null)
                {
                    _session.Open(g, null);
                    RebuildRows();
                    Status.Text = "Открыта последняя рабочая копия";
                }
            }
        }
        catch (Exception e) when (IsFileProblem(e)) { Status.Text = "Не удалось восстановить рабочую копию"; }
        try
        {
            _collection = await CollectionData.LoadAsync(LibraryFile);
            foreach (var (id, name) in _collection.Names.ToArray())
            {
                try { _mine.Add(new(id.ToString(), name, await GradientFile.LoadAsync(PresetFile(id)), "Мои")); }
                catch (Exception e) when (IsFileProblem(e)) { Status.Text = $"Не удалось открыть шаблон «{name}»"; }
            }
            CreatePalettes();
        }
        catch (Exception e) when (IsFileProblem(e)) { Status.Text = "Не удалось открыть библиотеку"; }
    }

    private void InitGallery()
    {
        string[] labels = ["Линия", "Радиус", "Зеркало", "Ромб", "Конус", "Спираль", "Волна", "Сетка", "Центры"];
        var baseGradient = GradientPresets.Default.WithAngle(117);
        foreach (var kind in Enum.GetValues<GradientKind>())
        {
            var g = baseGradient.WithShape(new(kind, Radius: .54, Turns: 2));
            var item = Tile(labels[(int)kind], g, 34);
            ToolTip.SetTip(item, Kinds[(int)kind]);
            item.Click += (_, _) =>
            {
                var old = _session.Current;
                SetGradient(old.WithShape(old.Shape with { Kind = kind }), Kinds[(int)kind]);
                ShowMotion(false);
                if (_compact) ArrangeWorkspace(WidthNow, null);
            };
            KindGrid.Children.Add(item);
        }
        Category.ItemsSource = new[] { "Все шаблоны", "Избранное", "Мои" }.Concat(
            GradientPresets.All.Select(p => p.Category).Distinct()).ToArray();
        Category.SelectionChanged += (_, _) => CreatePalettes();
        Category.SelectedIndex = 0;
        SavePreset.Click += async (_, _) =>
        {
            var gradient = _session.Current;
            var name = await Dialogs.NameAsync(this);
            if (string.IsNullOrWhiteSpace(name)) return;
            var id = Guid.NewGuid();
            try
            {
                if (_persist)
                {
                    Directory.CreateDirectory(Preferences.Folder);
                    await GradientFile.SaveAsync(PresetFile(id), gradient);
                }
                _mine.Insert(0, new(id.ToString(), name, gradient, "Мои"));
                _collection.Names.Add(id, name);
                Category.SelectedIndex = 2;
                CreatePalettes();
                ScheduleSave();
                Status.Text = $"Добавлен шаблон «{name}»";
            }
            catch (Exception e) when (IsFileProblem(e)) { Status.Text = e.Message; }
        };
        _autosave.Tick += async (_, _) => await SaveWorkspaceAsync();
        if (_persist) Opened += async (_, _) => await RestoreWorkspaceAsync();
    }

    private static Button Tile(string label, Gradient g, int height)
    {
        var swatch = new GradientSurface { Gradient = g, Height = height, Radius = 6 };
        var name = new TextBlock
        {
            Text = label, FontSize = height < 40 ? 10.5 : 11.5, TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        return new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(2), Padding = new Thickness(3, 3, 3, 5), Classes = { "palette" },
            Content = new StackPanel { Spacing = 4, Children = { swatch, name } }
        };
    }

    private void CreatePalettes()
    {
        _paletteButtons.Clear();
        PaletteGrid.Children.Clear();
        foreach (var preset in _mine.Concat(GradientPresets.All))
        {
            bool liked = _collection.Hearts.Contains(preset.Id);
            if (Category.SelectedIndex == 1 ? !liked : Category.SelectedIndex > 1 && preset.Category != Category.SelectedItem as string) continue;
            var button = Tile(preset.Name, preset.Gradient, 59);
            button.Classes.Set("selected", preset.Gradient.HasSameValues(_session.Current));
            ToolTip.SetTip(button, $"{preset.Name} · {preset.Category}");
            button.Click += (_, _) =>
            {
                StopPlayback();
                SetGradient(preset.Gradient, $"Шаблон «{preset.Name}»");
                if (preset.Category == "Анимированные") { ShowMotion(true); TogglePlay(); }
                if (_compact) ArrangeWorkspace(WidthNow, null);
            };
            var heart = new Button
            {
                Content = liked ? "♥" : "♡", FontSize = 15, Foreground = Brushes.White,
                Background = Brush.Parse("#77111524"), BorderThickness = default, Padding = default,
                Width = 24, Height = 24, CornerRadius = new CornerRadius(8),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(9)
            };
            ToolTip.SetTip(heart, liked ? "Убрать из избранного" : "В избранное");
            heart.Click += (_, _) =>
            {
                if (liked) _collection.Hearts.Remove(preset.Id);
                else _collection.Hearts.Add(preset.Id);
                ScheduleSave();
                CreatePalettes();
            };
            PaletteGrid.Children.Add(new Grid { Children = { button, heart } });
            _paletteButtons.Add((button, preset));
        }
        EmptyGallery.IsVisible = _paletteButtons.Count == 0;
        EmptyGallery.Text = Category.SelectedIndex == 1 ? "Нажмите на сердце у шаблона." : "Сохраните свой градиент кнопкой у заголовка.";
    }
}
