using System.Text.Json;
using Spektr.Core;
using Xunit;

namespace Spektr.Tests;

public sealed class CoreTests
{
    [Theory]
    [InlineData("#AbCdEf", "#ABCDEF")]
    [InlineData("112233", "#112233")]
    public void HexColorIsNormalized(string input, string expected)
    {
        Assert.Equal(expected, RgbColor.Parse(input).Hex);
    }

    [Theory]
    [InlineData("#123")]
    [InlineData("#GG0011")]
    [InlineData("#12345678")]
    public void InvalidHexIsRejected(string input)
    {
        Assert.False(RgbColor.TryParse(input, out _));
    }

    [Fact]
    public void AddedPointInterpolatesColorInLargestGap()
    {
        var gradient = new Gradient(90,
            [new ColorStop(RgbColor.Parse("#FFFFFF"), 100), new ColorStop(RgbColor.Parse("#000000"), 0)]);

        var expanded = gradient.AddStop();

        Assert.Equal(2, gradient.Stops.Count);
        Assert.Equal(new ColorStop(RgbColor.Parse("#808080"), 50), expanded.Stops[1]);
        Assert.True(expanded.RemoveStop(1).HasSameValues(gradient));
    }

    [Fact]
    public void IdenticalPositionsMakeAHardEdge()
    {
        var black = RgbColor.Parse("#000000");
        var white = RgbColor.Parse("#FFFFFF");
        var gradient = new Gradient(0, [new ColorStop(black, 50), new ColorStop(white, 50)]);

        Assert.Equal(black, gradient.ColorAt(49));
        Assert.Equal(white, gradient.ColorAt(50));
    }

    [Fact]
    public void DimensionsAreUsedWhenProjectingAngle()
    {
        var right = GradientPresets.Default.WithAngle(90).GetLine(100, 200);
        Assert.Equal(0, right.StartX, 8);
        Assert.Equal(100, right.EndX, 8);
        Assert.Equal(100, right.StartY, 8);
        Assert.Equal(100, right.EndY, 8);
        var diagonal = GradientPresets.Default.WithAngle(135).GetLine(100, 200);
        Assert.Equal(-25, diagonal.StartX, 8);
        Assert.Equal(25, diagonal.StartY, 8);
        Assert.Equal(125, diagonal.EndX, 8);
        Assert.Equal(175, diagonal.EndY, 8);
    }

    [Fact]
    public void SessionTracksChangesMadeWhileSaving()
    {
        var session = new GradientSession(GradientPresets.Default);
        var firstChange = session.Current.WithAngle(15);
        var events = 0;
        session.Changed += (_, _) => events++;

        session.Change(firstChange);
        session.Change(firstChange.WithAngle(25));
        session.MarkSaved(firstChange, "example.spektr.json");

        Assert.True(session.IsDirty);
        Assert.Equal(25, session.Current.Angle);
        Assert.Equal("example.spektr.json", session.FilePath);
        Assert.Equal(3, events);

        session.Open(firstChange, "example.spektr.json");
        Assert.False(session.IsDirty);
    }

    [Fact]
    public async Task SavingThenLoadingRestoresAngleColorsAndPositions()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "roundtrip.spektr.json");
        var original = GradientPresets.Default;
        await GradientFile.SaveAsync(path, original);

        var replacement = original.WithAngle(12).AddStop();
        await GradientFile.SaveAsync(path, replacement);

        Assert.True(replacement.HasSameValues(await GradientFile.LoadAsync(path)));
        Assert.Single(Directory.EnumerateFiles(folder.Path));
    }

    [Fact]
    public async Task FileWithMissingAngleCannotLoad()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "broken.spektr.json");
        await File.WriteAllTextAsync(path, """{"version":1,"stops":[{"color":"#000000","position":0},{"color":"#FFFFFF","position":100}]}""");

        await Assert.ThrowsAsync<JsonException>(() => GradientFile.LoadAsync(path));
    }

    [Fact]
    public void ExportersKeepStopsAndAreAvailableByFormat()
    {
        var gradient = GradientPresets.Default;
        Assert.Equal("background: linear-gradient(138deg, #4239D2 0%, #A345DB 52%, #FFA171 100%);",
            GradientExport.Find("CSS")!.Export(gradient));
        Assert.Contains("location: 0.52", GradientExport.Find("swiftui")!.Export(gradient));
        Assert.Contains("0.52f to Color(0xFFA345DB)", GradientExport.Find("compose")!.Export(gradient));
    }

    [Fact]
    public void ContrastUsesRelativeLuminanceAndChoosesTheHigherRatio()
    {
        var white = new ColorSample(RgbColor.Parse("#FFFFFF"));
        Assert.Equal(21, white.BlackContrast, 6);
        Assert.True(white.PreferBlack);
        var blue = new ColorSample(RgbColor.Parse("#0000FF"));
        Assert.Equal(8.59, blue.WhiteContrast, 2);
        Assert.False(blue.PreferBlack);
    }

    [Fact]
    public void UndoGroupsSliderMovementAndANewBranchClearsRedo()
    {
        var session = new GradientSession(GradientPresets.Default);
        session.Change(session.Current.WithAngle(12));
        session.Change(session.Current.WithAngle(15), continueDrag: true);
        session.Undo();
        Assert.False(session.CanUndo);
        Assert.False(session.IsDirty);
        Assert.True(session.CanRedo);
        session.Change(session.Current.Reverse());
        Assert.False(session.CanRedo);
        Assert.True(session.Current.Reverse().HasSameValues(GradientPresets.Default));
    }

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("spektr-test-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
