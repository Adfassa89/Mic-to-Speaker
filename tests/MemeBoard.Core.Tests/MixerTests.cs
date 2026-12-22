using MemeBoard.Core;

public class MixerTests
{
    static float[] Fill(float v, int n) => Enumerable.Repeat(v, n).ToArray();

    static Mixer WithMic(float level, int n, out MicBuffer mic)
    {
        mic = new MicBuffer(1000);
        mic.Write(Fill(level, n));
        return new Mixer(mic) { MemeVolume = 1f };
    }

    static float[] Read(Mixer m, int n) { var o = new float[n]; m.Read(o); return o; }

    static void Near(float expected, float actual) => Assert.Equal(expected, actual, 4);

    [Fact]
    public void VoicePassesUnchangedWithNoMeme()
    {
        var m = WithMic(0.25f, 8, out _);
        Assert.All(Read(m, 8), x => Near(0.25f, x));
    }

    [Fact]
    public void MemeIsAddedToVoice()
    {
        var m = WithMic(0.25f, 8, out _);
        m.MemeVolume = 0.5f;
        m.Play("a", Fill(0.5f, 8));
        Assert.All(Read(m, 8), x => Near(0.5f, x));
    }

    [Fact]
    public void SameIdRestarts()
    {
        var m = new Mixer(null) { MemeVolume = 1f };
        var s = new[] { 0.1f, 0.2f, 0.3f, 0.4f };
        m.Play("a", s);
        Read(m, 2);
        m.Play("a", s);
        Near(0.1f, Read(m, 1)[0]);
    }

    [Fact]
    public void DifferentIdsOverlap()
    {
        var m = new Mixer(null) { MemeVolume = 1f };
        m.Play("a", Fill(0.2f, 4));
        m.Play("b", Fill(0.3f, 4));
        Assert.All(Read(m, 4), x => Near(0.5f, x));
    }

    [Fact]
    public void FinishedSoundStopsPlaying()
    {
        var m = new Mixer(null) { MemeVolume = 1f };
        m.Play("a", Fill(0.2f, 2));
        Assert.True(m.IsPlaying);
        Assert.Equal(new[] { 0.2f, 0.2f, 0f, 0f }, Read(m, 4));
        Assert.False(m.IsPlaying);
    }

    [Fact]
    public void StopAllKeepsVoice()
    {
        var m = WithMic(0.25f, 8, out _);
        m.Play("a", Fill(0.5f, 8));
        m.StopAll();
        Assert.False(m.IsPlaying);
        Assert.All(Read(m, 8), x => Near(0.25f, x));
    }

    [Fact]
    public void LoudMixStaysInRange()
    {
        var m = new Mixer(null) { MemeVolume = 1f };
        foreach (var id in new[] { "a", "b", "c" }) m.Play(id, Fill(1f, 8));
        Assert.All(Read(m, 8), x => Assert.InRange(x, 0.8f, 1f));
    }
}
