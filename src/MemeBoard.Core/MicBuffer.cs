namespace MemeBoard.Core;

/// <summary>
/// Passes voice from the recording thread to the playback thread. When the two
/// devices' clocks drift apart it drops the oldest samples, so delay stays bounded.
/// </summary>
public sealed class MicBuffer(int maxSamples)
{
    private readonly float[] _ring = new float[maxSamples];
    private readonly Lock _gate = new();
    private int _start;
    private int _count;

    public int Count { get { lock (_gate) return _count; } }

    public void Write(ReadOnlySpan<float> samples)
    {
        lock (_gate)
        {
            if (samples.Length > _ring.Length) samples = samples[^_ring.Length..];
            int overflow = _count + samples.Length - _ring.Length;
            if (overflow > 0) Skip(overflow);

            int end = (_start + _count) % _ring.Length;
            int first = Math.Min(samples.Length, _ring.Length - end);
            samples[..first].CopyTo(_ring.AsSpan(end));
            samples[first..].CopyTo(_ring);
            _count += samples.Length;
        }
    }

    /// <summary>Fills <paramref name="output"/>, using silence for whatever is not available.</summary>
    public void Read(Span<float> output)
    {
        lock (_gate)
        {
            int n = Math.Min(output.Length, _count);
            int first = Math.Min(n, _ring.Length - _start);
            _ring.AsSpan(_start, first).CopyTo(output);
            _ring.AsSpan(0, n - first).CopyTo(output[first..]);
            output[n..].Clear();
            Skip(n);
        }
    }

    public void Clear() { lock (_gate) { _start = 0; _count = 0; } }

    private void Skip(int n)
    {
        _start = (_start + n) % _ring.Length;
        _count -= n;
    }
}
