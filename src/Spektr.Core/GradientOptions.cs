namespace Spektr.Core;

public enum GradientKind { Linear, Radial, Mirror, Diamond, Conic, Spiral, Wave, Mesh, Multiple }
public enum MotionKind { Rotation, Orbit, Pulse, Stops, Hue, Wave, Nodes, Fade, Combined }

public sealed record Shape(
    GradientKind Kind = GradientKind.Linear, double CenterX = .5, double CenterY = .5,
    double Radius = .62, double Scale = 1, int Repeat = 1, double Amplitude = .13,
    double Frequency = 3, int Turns = 3, bool Inverse = false, double Blending = .5)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Spatial => Kind is GradientKind.Mesh or GradientKind.Multiple;

    internal void Validate()
    {
        if (!Enum.IsDefined(Kind) || !Valid(CenterX, 0, 1) || !Valid(CenterY, 0, 1) ||
            !Valid(Radius, .02, 3) || !Valid(Scale, .05, 5) || Repeat is < 1 or > 12 ||
            !Valid(Amplitude, 0, .6) || !Valid(Frequency, .1, 16) || Turns is < 1 or > 12 ||
            !Valid(Blending, 0, 1))
            throw new ArgumentException("Параметры формы вне допустимого диапазона.");
    }

    internal static bool Valid(double value, double min, double max) => value >= min && value <= max;
}

public sealed record Motion(MotionKind Kind = MotionKind.Rotation, double Duration = 6,
    double Speed = 1, double Amplitude = .55, int Fps = 30, int Loops = 0,
    bool Backward = false, double Ease = .25)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public double CycleSeconds => Duration / Speed;

    internal void Validate()
    {
        if (!Enum.IsDefined(Kind) || !Shape.Valid(Duration, .5, 120) || !Shape.Valid(Speed, .1, 4) ||
            !Shape.Valid(Amplitude, 0, 1) || Fps is < 1 or > 60 || Loops is < 0 or > 100 ||
            !Shape.Valid(Ease, 0, 1))
            throw new ArgumentException("Проверьте параметры анимации.");
    }

    // Производные на границах совпадают, поэтому стык циклов незаметен.
    public double Phase(double seconds)
    {
        double cycles = seconds / CycleSeconds;
        double angle = Math.Tau * (cycles - Math.Floor(cycles));
        return (Backward ? -1 : 1) * (angle - Ease * Math.Sin(angle));
    }
}
