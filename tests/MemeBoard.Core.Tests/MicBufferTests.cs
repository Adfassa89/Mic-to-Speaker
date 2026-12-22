using MemeBoard.Core;

public class MicBufferTests
{
    [Fact]
    public void UnderrunIsSilence()
    {
        var b = new MicBuffer(10);
        b.Write([1f, 2f]);
        var o = new[] { 9f, 9f, 9f, 9f };
        b.Read(o);
        Assert.Equal(new[] { 1f, 2f, 0f, 0f }, o);
    }

    [Fact]
    public void DriftIsBounded()
    {
        var b = new MicBuffer(10);
        for (int i = 0; i < 25; i++) b.Write([i * 4f, i * 4f + 1, i * 4f + 2, i * 4f + 3]);
        Assert.InRange(b.Count, 1, 10);
        var o = new float[b.Count];
        b.Read(o);
        Assert.Equal(99f, o[^1]);
        Assert.Equal(100f - o.Length, o[0]);
    }

    [Fact]
    public void OneOversizedWriteKeepsNewest()
    {
        var b = new MicBuffer(4);
        b.Write([1f, 2f, 3f, 4f, 5f, 6f]);
        var o = new float[4];
        b.Read(o);
        Assert.Equal(new[] { 3f, 4f, 5f, 6f }, o);
    }
}
