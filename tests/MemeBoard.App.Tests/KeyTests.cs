using MemeBoard.App;
using MemeBoard.Core;

public class KeyTests
{
    static readonly HotKey V = new(0x2F, false), B = new(0x30, false);

    [Theory]
    [InlineData(0x4F, false, "Num 1")]
    [InlineData(0x4F, true, "End")]
    [InlineData(0x52, false, "Num 0")]
    [InlineData(0x40, false, "F6")]
    public void KeysHaveReadableNames(int scan, bool ext, string name) =>
        Assert.Equal(name, KeyNames.Of(new HotKey((ushort)scan, ext)));

    [Fact]
    public void DecodesDownAndUp()
    {
        Assert.Equal((new HotKey(0x4F, false), true), RawKeyListener.Decode(0x4F, 0, 0x61, 1));
        Assert.Equal((new HotKey(0x4F, true), false), RawKeyListener.Decode(0x4F, 3, 0x23, 1));
    }

    [Fact]
    public void IgnoresSimulatedAndFakeKeys()
    {
        Assert.Null(RawKeyListener.Decode(0x2F, 0, 0x56, 0));  // sent by software, such as our own talk key
        Assert.Null(RawKeyListener.Decode(0x2A, 2, 0xFF, 1));  // extra "shift" Windows adds around arrow keys
        Assert.Null(RawKeyListener.Decode(0x1D, 4, 0x13, 1));  // Pause
    }

    [Fact]
    public void TalkKeyIsPressedAndReleasedOnce()
    {
        var log = new List<(HotKey, bool)>();
        var t = new TalkKey((k, down) => log.Add((k, down)));
        t.Update(true, V); t.Update(true, V);
        t.Update(false, V); t.Update(false, V);
        Assert.Equal([(V, true), (V, false)], log);
    }

    [Fact]
    public void TalkKeyStaysDownWhileTheUserHoldsIt()
    {
        var log = new List<(HotKey, bool)>();
        var t = new TalkKey((k, down) => log.Add((k, down)));
        t.UserDown(V);
        t.Update(true, V);
        t.Update(false, V); // the sound ended, the user is still talking
        Assert.DoesNotContain((V, false), log);
    }

    [Fact]
    public void TalkKeyIsPressedAgainIfTheUserLetsGoDuringASound()
    {
        var log = new List<(HotKey, bool)>();
        var t = new TalkKey((k, down) => log.Add((k, down)));
        t.UserDown(V);
        t.Update(true, V);
        t.UserUp(V);
        Assert.Equal((V, true), log[^1]);
        t.Update(false, V);
        Assert.Equal((V, false), log[^1]);
    }

    [Fact]
    public void ReleaseAlwaysLetsGo()
    {
        var log = new List<(HotKey, bool)>();
        var t = new TalkKey((k, down) => log.Add((k, down)));
        t.Release();
        t.Update(true, V);
        t.Update(true, B); // the user changed the key while a sound was playing
        t.Release();
        Assert.Equal([(V, true), (V, false), (B, true), (B, false)], log);
        t.Update(true, null);
        Assert.Equal(4, log.Count);
    }
}
