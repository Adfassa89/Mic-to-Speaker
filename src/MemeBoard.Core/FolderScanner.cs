namespace MemeBoard.Core;

/// <summary>
/// Lists the audio files in the user's folder and reports changes. It only ever reads.
/// </summary>
public sealed class FolderScanner : IDisposable
{
    public static readonly IReadOnlyList<string> Extensions = [".mp3", ".wav", ".m4a", ".aac", ".wma", ".flac", ".ogg"];

    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan Recheck = TimeSpan.FromSeconds(3);

    private readonly Lock _gate = new();
    private readonly Timer _timer;
    private FileSystemWatcher? _watcher;
    private string? _folder;
    private bool _changed;
    private bool _disposed;

    public FolderScanner() => _timer = new Timer(_ => OnTimer());

    /// <summary>Gives the folder and its files. Raised on a background thread.</summary>
    public event Action<string, IReadOnlyList<string>>? Changed;

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> Scan(string folder)
    {
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            return [.. Directory.EnumerateFiles(folder, "*", options).Where(IsSupported).Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    public void Watch(string? folder)
    {
        lock (_gate)
        {
            _folder = folder;
            StopWatcher();
            TryStartWatcher();
            Schedule(folder is null ? Timeout.InfiniteTimeSpan : Recheck);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            StopWatcher();
            _timer.Dispose();
        }
    }

    /// <summary>Runs after changes settle, and regularly to notice a drive leaving or returning.</summary>
    private void OnTimer()
    {
        string? folder;
        bool report;
        lock (_gate)
        {
            if (_disposed || _folder is null) return;
            folder = _folder;
            report = _changed;
            _changed = false;
            bool exists = Directory.Exists(folder);
            if (_watcher is not null && !exists) { StopWatcher(); report = true; }
            else if (_watcher is null && exists) { TryStartWatcher(); report = _watcher is not null; }
            Schedule(Recheck);
        }
        if (report) Changed?.Invoke(folder, Scan(folder));
    }

    private void OnFileEvent()
    {
        lock (_gate)
        {
            _changed = true;
            Schedule(Settle);
        }
    }

    private void TryStartWatcher()
    {
        if (_folder is null || !Directory.Exists(_folder)) return;
        try
        {
            var w = new FileSystemWatcher(_folder) { IncludeSubdirectories = true };
            w.Created += (_, _) => OnFileEvent();
            w.Deleted += (_, _) => OnFileEvent();
            w.Renamed += (_, _) => OnFileEvent();
            w.Changed += (_, _) => OnFileEvent();
            w.Error += (_, _) => { lock (_gate) StopWatcher(); }; // the timer starts a new one
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _watcher = null; // the timer tries again
        }
    }

    private void StopWatcher()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    private void Schedule(TimeSpan due)
    {
        if (!_disposed) _timer.Change(due, Timeout.InfiniteTimeSpan);
    }
}
