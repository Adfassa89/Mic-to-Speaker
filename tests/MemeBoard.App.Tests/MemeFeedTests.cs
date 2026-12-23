using MemeBoard.App;

public class MemeFeedTests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), "mb-feed-" + Guid.NewGuid());
    public MemeFeedTests() => File.WriteAllBytes(_path, new byte[MemeFeed.FileSize]);
    public void Dispose() => File.Delete(_path);

    static float[] Constant(double seconds, float level) => [.. Enumerable.Repeat(level, (int)(48000 * seconds) * 2)];

    (int Version, long Written, float[] Ring) Look()
    {
        using var f = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new BinaryReader(f);
        int version = r.ReadInt32();
        r.ReadInt32();
        long written = r.ReadInt64();
        return (version, written, [.. Enumerable.Range(0, MemeFeed.Length).Select(_ => r.ReadSingle())]);
    }

    static void WaitUntilSilent(MemeFeed feed)
    {
        Assert.True(SpinWait.SpinUntil(() => !feed.Mixer.IsPlaying, 5000));
        Thread.Sleep(400);
    }

    [Fact]
    public void WritesTheSoundWithVolumeAndThenStops()
    {
        using var feed = new MemeFeed(_path);
        Thread.Sleep(100);
        Assert.Equal((1, 0L), (Look().Version, Look().Written)); // nothing is sent while nothing plays
        feed.Mixer.MemeVolume = 0.5f;
        feed.Mixer.Play("a", Constant(0.1, 0.6f));
        WaitUntilSilent(feed);
        var (_, written, ring) = Look();
        Assert.InRange(written, 4800 + 2400, 4800 * 4);
        Assert.Equal(4800, ring.Count(x => Math.Abs(x - 0.3f) < 0.001f));
        Assert.All(ring.Skip((int)written - 2400).Take(2400), x => Assert.Equal(0, x));
        Thread.Sleep(200);
        Assert.Equal(written, Look().Written);
    }

    [Fact]
    public void ContinuesAfterARestartAndPastTheEndOfTheLoop()
    {
        using (var feed = new MemeFeed(_path))
        {
            feed.Mixer.MemeVolume = 1;
            feed.Mixer.Play("a", Constant(0.9, 0.5f));
            WaitUntilSilent(feed);
        }
        long before = Look().Written;
        using (var feed = new MemeFeed(_path))
        {
            feed.Mixer.MemeVolume = 1;
            feed.Mixer.Play("b", Constant(0.3, 0.25f));
            WaitUntilSilent(feed);
        }
        var (_, written, ring) = Look();
        Assert.True(written > before + 14400 && written > MemeFeed.Length);
        Assert.Equal(14400, ring.Count(x => Math.Abs(x - 0.25f) < 0.001f));
    }

    [Fact]
    public void SendsAtTheSpeedOfRealTime()
    {
        using var feed = new MemeFeed(_path);
        feed.Mixer.Play("a", Constant(10, 0.5f));
        Thread.Sleep(300);
        long a = Look().Written;
        var time = System.Diagnostics.Stopwatch.StartNew();
        Thread.Sleep(1500);
        long b = Look().Written;
        Assert.InRange((b - a) / time.Elapsed.TotalSeconds, 45_000, 51_000);
    }

    [Fact]
    public void StopAllIsImmediate()
    {
        using var feed = new MemeFeed(_path);
        feed.Mixer.Play("a", Constant(10, 0.5f));
        Thread.Sleep(200);
        feed.Mixer.StopAll();
        Thread.Sleep(60);
        long after = Look().Written;
        Thread.Sleep(300);
        var (_, written, ring) = Look();
        Assert.True(written - after < 4 * 4800);
        for (long i = after; i < written; i++) Assert.Equal(0, ring[i % MemeFeed.Length]);
    }

    [Fact]
    public void AMissingOrDamagedFileIsReported()
    {
        Assert.Throws<FileNotFoundException>(() => new MemeFeed(_path + "-none"));
        File.WriteAllBytes(_path, new byte[10]);
        Assert.Throws<InvalidDataException>(() => new MemeFeed(_path));
    }
}
