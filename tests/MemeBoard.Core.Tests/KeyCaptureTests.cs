using MemeBoard.Core;

public class KeyCaptureTests
{
    static readonly HotKey F6 = new(0x40, false), Enter = new(0x1C, false), Tab = new(0x0F, false), Alt = new(0x38, false), Ctrl = new(0x1D, false);
    readonly KeyCapture _c = new();
    readonly List<(string, HotKey)> _got = [];
    public KeyCaptureTests() => _c.Captured += (t, k) => _got.Add((t, k));

    [Fact]
    public void NextKeyIsCapturedOnce()
    {
        _c.Begin("a");
        _c.KeyDown(F6); _c.KeyUp(F6); _c.KeyDown(F6);
        Assert.Equal([("a", F6)], _got);
        Assert.Null(_c.Target);
    }

    [Fact]
    public void KeyHeldSinceBeforeIsIgnored()
    {
        _c.KeyDown(Enter); // pressed the key box with Enter
        _c.Begin("a");
        _c.KeyDown(Enter); // auto-repeat
        Assert.Empty(_got);
        _c.KeyUp(Enter);
        _c.KeyDown(F6);
        Assert.Equal([("a", F6)], _got);
    }

    [Fact]
    public void AltTabIsNotCaptured()
    {
        _c.Begin("a");
        _c.KeyDown(Alt); _c.KeyDown(Tab); _c.KeyUp(Tab); _c.KeyUp(Alt);
        Assert.Empty(_got);
        Assert.Equal("a", _c.Target);
    }

    [Fact]
    public void ModifierAloneIsCapturedWhenReleased()
    {
        _c.Begin("talk");
        _c.KeyDown(Ctrl);
        Assert.Empty(_got);
        _c.KeyUp(Ctrl);
        Assert.Equal([("talk", Ctrl)], _got);
    }

    [Fact]
    public void CancelStopsWaiting()
    {
        _c.Begin("a");
        _c.Cancel();
        _c.KeyDown(F6);
        Assert.Empty(_got);
    }

    [Fact]
    public void ChosenKeyIsSwallowedUntilReleased()
    {
        _c.Begin("a");
        Assert.True(_c.SwallowsKeys);
        _c.KeyDown(Enter);
        Assert.True(_c.SwallowsKeys);
        _c.KeyUp(Enter);
        Assert.False(_c.SwallowsKeys);
    }
}
