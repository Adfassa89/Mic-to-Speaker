namespace MemeBoard.Core;

/// <summary>The test beep, and how to recognise it in a recording. Everything is mono at 48 kHz.</summary>
public static class Tone
{
    public const int Rate = 48000;
    private const double Pitch = 1000, Step = 2 * Math.PI * Pitch / Rate;

    public static float[] Beep() => [.. Enumerable.Range(0, Rate).Select(i => 0.3f * (float)Math.Sin(i * Step))];

    /// <summary>How loud the beep's pitch is in part of a recording.</summary>
    public static double Level(IReadOnlyList<float> samples, int from, int count)
    {
        double re = 0, im = 0;
        for (int i = 0; i < count; i++)
        {
            re += samples[from + i] * Math.Cos(i * Step);
            im += samples[from + i] * Math.Sin(i * Step);
        }
        return 2 * Math.Sqrt(re * re + im * im) / count;
    }

    public static bool Heard(double before, double after) => after > 0.02 && after > before * 4;
}
