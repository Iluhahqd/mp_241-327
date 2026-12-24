namespace Spektr.Core;

public sealed class GradientSession(Gradient initialGradient)
{
    private Gradient _savedGradient = initialGradient;
    private readonly Stack<Gradient> _undo = new();
    private readonly Stack<Gradient> _redo = new();

    public Gradient Current { get; private set; } = initialGradient;
    public Gradient Saved => _savedGradient;
    public string? FilePath { get; private set; }
    public bool IsDirty => !Current.HasSameValues(_savedGradient);
    public bool CanUndo => _undo.Count > 0;
    public IReadOnlyList<Gradient> History => _undo.ToArray();
    public bool CanRedo => _redo.Count > 0;

    public event EventHandler? Changed;

    public void Change(Gradient gradient, bool continueDrag = false)
    {
        if (Current.HasSameValues(gradient))
            return;

        // Одно перемещение ползунка можно отменить за один шаг.
        if (!continueDrag || !CanUndo)
            _undo.Push(Current);
        _redo.Clear();
        Current = gradient;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Undo() => Restore(_undo, _redo);
    public void Redo() => Restore(_redo, _undo);

    private void Restore(Stack<Gradient> source, Stack<Gradient> destination)
    {
        if (!source.TryPop(out var previous))
            return;

        destination.Push(Current);
        Current = previous;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Open(Gradient gradient, string? path)
    {
        _undo.Clear();
        _redo.Clear();
        Current = gradient;
        MarkSaved(gradient, path);
    }

    public void MarkSaved(Gradient savedGradient, string? path)
    {
        _savedGradient = savedGradient;
        FilePath = path;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
