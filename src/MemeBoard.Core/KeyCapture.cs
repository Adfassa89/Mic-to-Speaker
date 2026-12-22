namespace MemeBoard.Core;

/// <summary>Waits for the user to press the key they want. Must be told about every key press.</summary>
public sealed class KeyCapture
{
    private readonly HashSet<HotKey> _held = [];
    private HotKey? _loneModifier; // Ctrl, Shift, Alt or Win counts only if nothing else is pressed with it
    private bool _chosenKeyIsDown;

    /// <summary>What the key is for, or null when not waiting.</summary>
    public string? Target { get; private set; }

    /// <summary>True while key presses must not also click buttons in the window.</summary>
    public bool SwallowsKeys => Target is not null || _chosenKeyIsDown;

    public event Action<string, HotKey>? Captured;

    public void Begin(string target)
    {
        Target = target;
        _loneModifier = null;
    }

    public void Cancel() => Target = null;

    public void KeyDown(HotKey key)
    {
        if (!_held.Add(key) || Target is null) return;
        _loneModifier = IsModifier(key) ? key : null;
        if (IsModifier(key) || _held.Any(IsAltOrWin)) return; // Alt+Tab is switching windows, not choosing Tab
        _chosenKeyIsDown = true;
        Finish(key);
    }

    public void KeyUp(HotKey key)
    {
        _held.Remove(key);
        _chosenKeyIsDown = false;
        if (Target is not null && _loneModifier == key) Finish(key);
    }

    private void Finish(HotKey key)
    {
        string target = Target!;
        Target = null;
        Captured?.Invoke(target, key);
    }

    private static bool IsAltOrWin(HotKey k) => k.ScanCode == 0x38 || (k.Extended && k.ScanCode is 0x5B or 0x5C);

    private static bool IsModifier(HotKey k) => IsAltOrWin(k) || k.ScanCode == 0x1D || (!k.Extended && k.ScanCode is 0x2A or 0x36);
}
