using MemeBoard.Core;

public class FeedClockTests
{
    static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void TenMillisecondsIs480Samples()
    {
        var c = new FeedClock();
        Assert.Equal(0, c.Due(Ms(1000))); // the first call only starts the clock
        Assert.Equal(480, c.Due(Ms(1010)));
        Assert.Equal(0, c.Due(Ms(1010)));
    }

    [Fact]
    public void UnevenStepsNeverLoseASample()
    {
        var c = new FeedClock();
        var random = new Random(1);
        c.Due(Ms(0));
        double t = 0;
        int total = 0;
        while (t < 10_000)
        {
            t = Math.Min(10_000, t + random.NextDouble() * 20);
            total += c.Due(Ms(t));
        }
        Assert.InRange(total, 479_999, 480_000);
    }

    [Fact]
    public void AfterALongPauseItDoesNotRaceToCatchUp()
    {
        var c = new FeedClock();
        c.Due(Ms(0));
        Assert.InRange(c.Due(Ms(3000)), 1, FeedClock.Most);
        Assert.Equal(480, c.Due(Ms(3010)));
    }

    [Fact]
    public void ResetStartsAgain()
    {
        var c = new FeedClock();
        c.Due(Ms(0));
        c.Reset();
        Assert.Equal(0, c.Due(Ms(500)));
    }
}
