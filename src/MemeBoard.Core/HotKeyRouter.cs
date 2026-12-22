namespace MemeBoard.Core;

/// <summary>Turns key presses into "play this" and "stop" requests.</summary>
public sealed class HotKeyRouter(AppSettings settings)
{
    private readonly HashSet<HotKey> _held = [];

    public bool Enabled { get; set; } = true;
    public event Action<string>? PlayRequested;
    public event Action? StopRequested;

    public void KeyDown(HotKey key)
    {
        // Windows repeats "down" while a key is held; only the first one counts.
        if (!_held.Add(key) || !Enabled) return;

        if (key == settings.StopKey) StopRequested?.Invoke();
        else if (settings.Sounds.Find(s => s.Key == key && !s.Missing) is { } sound) PlayRequested?.Invoke(sound.Id);
    }

    public void KeyUp(HotKey key) => _held.Remove(key);
}
