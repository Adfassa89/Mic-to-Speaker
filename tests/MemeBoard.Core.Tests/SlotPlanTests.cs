using MemeBoard.Core;

public class SlotPlanTests
{
    [Fact]
    public void EmptyMicrophoneTriesPlacesAfterVoiceCleanUpFirst() => Assert.Equal([5, 1, 6, 7], SlotPlan.Order([]));

    [Theory]
    [InlineData(new[] { 5 }, new[] { 6, 7 })]
    [InlineData(new[] { 6, 7 }, new[] { 5 })]
    [InlineData(new[] { 5, 6, 7 }, new int[0])]
    [InlineData(new[] { 2 }, new[] { 1 })]        // 5 to 7 would switch the other software's effect off
    [InlineData(new[] { 1 }, new int[0])]
    [InlineData(new[] { 1, 2, 5 }, new[] { 6, 7 })]
    [InlineData(new[] { 13 }, new int[0])]        // newer list-style effects: leave alone
    [InlineData(new[] { 5, 15 }, new int[0])]
    public void NeverUsesOrDisablesAnOccupiedPlace(int[] used, int[] expected) => Assert.Equal(expected, SlotPlan.Order(used));

    [Fact]
    public void NeverUsesThePlaceThatBreaksMicrophones()
    {
        int[] all = [1, 2, 5, 6, 7, 13, 14, 15];
        for (int mask = 0; mask < 1 << all.Length; mask++)
        {
            var used = all.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
            var order = SlotPlan.Order(used);
            Assert.DoesNotContain(2, order);
            Assert.Empty(order.Intersect(used));
        }
    }
}

public class ToneTests
{
    static float[] Noise(float level) { var r = new Random(1); return [.. Enumerable.Range(0, 48000).Select(_ => (float)(r.NextDouble() * 2 - 1) * level)]; }

    [Fact]
    public void MeasuresTheBeep() => Assert.Equal(0.3, Tone.Level(Tone.Beep(), 0, 24000), 2);

    [Fact]
    public void BeepIsHeardThroughRoomNoise()
    {
        var quiet = Noise(0.05f);
        var loud = quiet.Zip(Tone.Beep(), (a, b) => a + b * 0.3f).ToArray(); // microphone volume turned down
        Assert.True(Tone.Heard(Tone.Level(quiet, 0, 24000), Tone.Level(loud, 0, 24000)));
    }

    [Fact]
    public void LoudTalkingAloneIsNotABeep()
    {
        var talk = Noise(0.8f);
        Assert.False(Tone.Heard(Tone.Level(talk, 0, 24000), Tone.Level(talk, 24000, 24000)));
        Assert.False(Tone.Heard(0, 0));
    }
}
