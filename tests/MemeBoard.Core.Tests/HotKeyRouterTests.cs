using MemeBoard.Core;

public class HotKeyRouterTests
{
    static readonly HotKey Num1 = new(0x4F, false);
    readonly AppSettings _s = new() { Sounds = [new("a", "a", "a.wav", SoundSource.BuiltIn, Num1)] };
    readonly HotKeyRouter _r;
    readonly List<string> _log = [];

    public HotKeyRouterTests()
    {
        _r = new HotKeyRouter(_s);
        _r.PlayRequested += _log.Add;
        _r.StopRequested += () => _log.Add("STOP");
    }

    [Fact]
    public void HeldKeyPlaysOnce()
    {
        _r.KeyDown(Num1); _r.KeyDown(Num1); _r.KeyDown(Num1);
        Assert.Equal(["a"], _log);
        _r.KeyUp(Num1);
        _r.KeyDown(Num1);
        Assert.Equal(["a", "a"], _log);
    }

    [Fact]
    public void DisabledRouterIgnoresKeys()
    {
        _r.Enabled = false;
        _r.KeyDown(Num1);
        _r.KeyDown(_s.StopKey);
        Assert.Empty(_log);
    }

    [Fact]
    public void StopKeyRaisesStop()
    {
        _r.KeyDown(_s.StopKey);
        Assert.Equal(["STOP"], _log);
    }

    [Fact]
    public void ExtendedKeyIsADifferentKey()
    {
        _r.KeyDown(new HotKey(0x4F, true)); // "End", not "Num 1"
        Assert.Empty(_log);
    }

    [Fact]
    public void MissingSoundIsNotPlayed()
    {
        _s.Sounds[0].Missing = true;
        _r.KeyDown(Num1);
        Assert.Empty(_log);
    }
}
