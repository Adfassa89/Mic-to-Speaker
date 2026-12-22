namespace MemeBoard.Core;

/// <summary>Adds any number of playing sounds on top of an optional live voice.</summary>
public sealed class Mixer(MicBuffer? mic)
{
    private sealed class Voice(string id, float[] samples)
    {
        public readonly string Id = id;
        public readonly float[] Samples = samples;
        public int Position;
    }

    private readonly Lock _gate = new();
    private readonly List<Voice> _voices = [];
    private volatile float _memeVolume = 0.7f;

    public float MemeVolume { get => _memeVolume; set => _memeVolume = value; }

    public bool IsPlaying { get { lock (_gate) return _voices.Count > 0; } }

    /// <summary>Starts a sound. If the same sound is already playing, it restarts.</summary>
    public void Play(string id, float[] samples)
    {
        lock (_gate)
        {
            _voices.RemoveAll(v => v.Id == id);
            if (samples.Length > 0) _voices.Add(new Voice(id, samples));
        }
    }

    public void StopAll() { lock (_gate) _voices.Clear(); }

    public void Read(Span<float> output)
    {
        if (mic is null) output.Clear();
        else mic.Read(output);

        float volume = _memeVolume;
        lock (_gate)
        {
            foreach (var v in _voices)
            {
                int n = Math.Min(output.Length, v.Samples.Length - v.Position);
                for (int i = 0; i < n; i++) output[i] += v.Samples[v.Position + i] * volume;
                v.Position += n;
            }
            _voices.RemoveAll(static v => v.Position >= v.Samples.Length);
        }

        for (int i = 0; i < output.Length; i++) output[i] = Limit(output[i]);
    }

    /// <summary>Leaves normal levels untouched and bends loud peaks so they never exceed 1.</summary>
    private static float Limit(float x)
    {
        float a = Math.Abs(x);
        return a <= 0.8f ? x : MathF.CopySign(0.8f + 0.2f * MathF.Tanh((a - 0.8f) / 0.2f), x);
    }
}
