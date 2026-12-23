using MemeBoard.App;
using MemeBoard.Core;

public class MessagesTests
{
    [Fact]
    public void EveryProblemSaysWhatToDoNext()
    {
        foreach (var state in Enum.GetValues<EngineState>())
        {
            Assert.NotEqual("", Messages.Status(state, headphonesMissing: false).Text);
            var banner = Messages.Banner(state, cableIsWindowsOutput: false);
            if (state is EngineState.Running or EngineState.Reconnecting or EngineState.NoMic or EngineState.MicMissing) Assert.Null(banner);
            else
            {
                Assert.NotNull(banner);
                Assert.True(banner.Text.Length > 30 && banner.Button != "" && banner.Target != "");
            }
        }
    }

    [Theory]
    [InlineData(EngineState.NeedsSetup, "Set up")]
    [InlineData(EngineState.NeedsRepair, "Repair")]
    [InlineData(EngineState.EnhancementsOff, "Open sound settings")]
    [InlineData(EngineState.MicOccupied, "Show options")]
    public void ButtonsForTheInMicRoute(EngineState state, string button) => Assert.Equal(button, Messages.Banner(state, false)!.Button);

    [Fact]
    public void DiscordStepsNameTheRightMicrophone()
    {
        Assert.Contains("Headset (Buds)", Messages.DiscordInput(Route.InMic, "Headset (Buds)"));
        Assert.Contains("CABLE Output", Messages.DiscordInput(Route.Cable, "Headset (Buds)"));
        Assert.DoesNotContain("CABLE", Messages.DiscordInput(Route.InMic, null));
    }
}
