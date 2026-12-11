namespace Spektr.Core;

public sealed class GradientSession
{
    private Gradient _savedGradient;

    public GradientSession(Gradient initialGradient)
    {
        Current = initialGradient;
        _savedGradient = initialGradient;
    }

    public Gradient Current { get; private set; }
    public string? FilePath { get; private set; }
    public bool IsDirty => !Current.HasSameValues(_savedGradient);

    public event EventHandler? Changed;

    public void Change(Gradient gradient)
    {
        if (Current.HasSameValues(gradient))
            return;

        Current = gradient;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Open(Gradient gradient, string path)
    {
        Current = gradient;
        _savedGradient = gradient;
        FilePath = path;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void MarkSaved(Gradient savedGradient, string path)
    {
        _savedGradient = savedGradient;
        FilePath = path;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
