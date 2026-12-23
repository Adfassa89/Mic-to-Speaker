namespace MemeBoard.Core;

/// <summary>Tells how many samples to write so that sound is sent at exactly the speed it is heard.</summary>
public sealed class FeedClock
{
    public const int SampleRate = 48000;
    /// <summary>0.1 s. After a longer pause, such as the PC sleeping, the rest is skipped.</summary>
    public const int Most = SampleRate / 10;

    private TimeSpan? _start;
    private long _sent;

    public void Reset() => _start = null;

    public int Due(TimeSpan now)
    {
        if (_start is null)
        {
            _start = now;
            _sent = 0;
        }
        long due = (now - _start.Value).Ticks * SampleRate / TimeSpan.TicksPerSecond - _sent;
        _sent += due;
        return (int)Math.Clamp(due, 0, Most);
    }
}
