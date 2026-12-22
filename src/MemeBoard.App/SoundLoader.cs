using MemeBoard.Core;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MemeBoard.App;

/// <summary>The message is written for the user and shown as it is.</summary>
public sealed class SoundLoadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Decodes audio files to 48 kHz stereo samples at an even loudness.</summary>
public static class SoundLoader
{
    public const int SampleRate = 48000;
    private const int MaxSeconds = 60;
    private const float TargetPeak = 0.8f;
    private const string NotASound = "This file isn't a sound I can play. Try an MP3, WAV, M4A, AAC, WMA, FLAC or OGG.";

    public static float[] Load(string path)
    {
        if (!File.Exists(path)) throw new SoundLoadException("I can't find this file any more.");
        if (!FolderScanner.IsSupported(path)) throw new SoundLoadException(NotASound);
        return Decode(() => Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase)
            ? new VorbisWaveReader(path)
            : new MediaFoundationReader(path, new() { RequestFloatOutput = true }));
    }

    public static float[] LoadBuiltIn(string id) => Decode(() => new WaveFileReader(
        typeof(SoundLoader).Assembly.GetManifestResourceStream(id) ?? throw new FileNotFoundException(id)));

    /// <summary>Checks a file and copies it into the app's own folder. Returns the new file name.</summary>
    public static string Import(string path, string soundsFolder)
    {
        Load(path);
        try
        {
            Directory.CreateDirectory(soundsFolder);
            string stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path), name = stem + ext;
            for (int i = 2; File.Exists(Path.Combine(soundsFolder, name)); i++) name = $"{stem} ({i}){ext}";
            File.Copy(path, Path.Combine(soundsFolder, name));
            return name;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SoundLoadException("I couldn't copy this file. Check that your disk isn't full and try again.", e);
        }
    }

    private static float[] Decode(Func<WaveStream> open)
    {
        try
        {
            using var reader = open();
            var samples = ReadAll(ToStereo48(reader.ToSampleProvider()));
            if (samples.Length == 0) throw new SoundLoadException(NotASound);
            Normalise(samples);
            return samples;
        }
        catch (Exception e) when (e is not SoundLoadException)
        {
            throw new SoundLoadException(NotASound, e);
        }
    }

    private static ISampleProvider ToStereo48(ISampleProvider s)
    {
        if (s.WaveFormat.Channels == 1) s = new MonoToStereoSampleProvider(s);
        else if (s.WaveFormat.Channels > 2) s = new MultiplexingSampleProvider([s], 2); // front left and right
        return s.WaveFormat.SampleRate == SampleRate ? s : new WdlResamplingSampleProvider(s, SampleRate);
    }

    private static float[] ReadAll(ISampleProvider source)
    {
        const int max = MaxSeconds * SampleRate * 2;
        var all = new List<float>(SampleRate * 4);
        var block = new float[SampleRate / 5 * 2];
        for (int n; (n = source.Read(block, 0, block.Length)) > 0;)
        {
            all.AddRange(block.AsSpan(0, n));
            if (all.Count > max) throw new SoundLoadException("This sound is longer than 60 seconds. Please use a shorter one.");
        }
        if (all.Count % 2 != 0) all.RemoveAt(all.Count - 1);
        return [.. all];
    }

    private static void Normalise(float[] samples)
    {
        float peak = 0;
        foreach (float x in samples) peak = Math.Max(peak, Math.Abs(x));
        if (peak < 0.001f) return; // silence: do not turn hiss into noise
        float gain = TargetPeak / peak;
        for (int i = 0; i < samples.Length; i++) samples[i] *= gain;
    }
}
