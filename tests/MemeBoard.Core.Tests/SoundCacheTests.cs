using MemeBoard.Core;

public class SoundCacheTests
{
    static SoundEntry E(string id, HotKey? key = null) => new(id, id, id, SoundSource.Added, key);
    readonly List<string> _loads = [];
    SoundCache Make(int spare = 2) => new(e => { lock (_loads) _loads.Add(e.Id); return [1f]; }, spare);

    [Fact]
    public async Task LoadsOnlyOnce()
    {
        var c = Make();
        await c.Get(E("a"));
        await c.Get(E("a"));
        Assert.Equal(["a"], _loads);
    }

    [Fact]
    public async Task ForgetsOldestSoundWithoutKey()
    {
        var c = Make(spare: 2);
        await c.Get(E("keyed", new HotKey(1, false)));
        foreach (var id in new[] { "a", "b", "c" }) await c.Get(E(id));
        _loads.Clear();
        await c.Get(E("keyed", new HotKey(1, false)));
        await c.Get(E("c"));
        Assert.Empty(_loads);
        await c.Get(E("a"));
        Assert.Equal(["a"], _loads);
    }

    [Fact]
    public async Task FailedLoadIsTriedAgain()
    {
        int n = 0;
        var c = new SoundCache(_ => n++ == 0 ? throw new IOException("busy") : [1f], 2);
        await Assert.ThrowsAsync<IOException>(() => c.Get(E("a")));
        var samples = await c.Get(E("a"));
        Assert.Single(samples);
    }

    [Fact]
    public async Task ForgetReloads()
    {
        var c = Make();
        await c.Get(E("a"));
        c.Forget("a");
        await c.Get(E("a"));
        Assert.Equal(["a", "a"], _loads);
    }
}
