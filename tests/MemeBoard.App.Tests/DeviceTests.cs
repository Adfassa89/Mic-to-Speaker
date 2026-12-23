using MemeBoard.App;
using MemeBoard.App.MicSetup;
using MemeBoard.Core;

public class DeviceTests
{
    static AudioDevice D(string name) => new(name, name);

    [Fact]
    public void FindsCableInput()
    {
        var cable = D("CABLE Input (VB-Audio Virtual Cable)");
        Assert.Equal(cable, Devices.FindCable([D("Headphones (USB)"), cable]));
        Assert.Null(Devices.FindCable([D("Headphones (USB)")]));
    }

    [Theory]
    [InlineData("CABLE Output (VB-Audio Virtual Cable)", true)]
    [InlineData("CABLE Input (VB-Audio Virtual Cable)", true)]
    [InlineData("CABLE In 16ch (VB-Audio Virtual Cable)", true)]
    [InlineData("Microphone (USB Headset)", false)]
    public void CableIsNeverOfferedAsMic(string name, bool cable) => Assert.Equal(cable, Devices.IsVirtualCable(name));

    [Fact]
    public void AutomaticMicSkipsCableAndStereoMix()
    {
        AudioDevice mix = D("Stereo Mix (Realtek)"), webcam = D("Microphone (Webcam)"), headset = D("Headset (USB)"), cable = D("CABLE Output (VB-Audio Virtual Cable)");
        List<AudioDevice> mics = [mix, webcam, headset]; // the cable is never in this list
        Assert.Equal(headset, Devices.PickMic(mics, [cable, headset]));
        Assert.Equal(webcam, Devices.PickMic(mics, [cable, mix]));
        Assert.Null(Devices.PickMic([mix], [mix]));
    }

    [Theory]
    [InlineData(false, false, true, true, true, false, EngineState.NoCable)]
    [InlineData(true, true, false, false, false, false, EngineState.NoMic)]
    [InlineData(true, true, true, false, false, false, EngineState.MicMissing)]
    [InlineData(true, true, true, true, false, true, EngineState.MicBlocked)]
    [InlineData(true, true, true, true, false, false, EngineState.Reconnecting)]
    [InlineData(true, false, true, true, true, false, EngineState.Reconnecting)]
    [InlineData(true, true, true, true, true, false, EngineState.Running)]
    public void StateSaysWhatIsWrong(bool cableFound, bool cableOpen, bool anyMic, bool micFound, bool micOpen, bool micBlocked, EngineState expected) =>
        Assert.Equal(expected, AudioEngine.Decide(cableFound, cableOpen, anyMic, micFound, micOpen, micBlocked));

    [Theory]
    [InlineData(false, false, MicStatus.NotSetUp, false, EngineState.NoMic)]
    [InlineData(true, false, MicStatus.NotSetUp, false, EngineState.MicMissing)]
    [InlineData(true, true, MicStatus.NotSetUp, false, EngineState.NeedsSetup)]
    [InlineData(true, true, MicStatus.Outdated, false, EngineState.NeedsRepair)]
    [InlineData(true, true, MicStatus.EnhancementsOff, false, EngineState.EnhancementsOff)]
    [InlineData(true, true, MicStatus.Occupied, false, EngineState.MicOccupied)]
    [InlineData(true, true, MicStatus.Ready, false, EngineState.Reconnecting)]
    [InlineData(true, true, MicStatus.Ready, true, EngineState.Running)]
    public void StateOfTheInMicRoute(bool anyMic, bool micFound, MicStatus status, bool feedOpen, EngineState expected) =>
        Assert.Equal(expected, AudioEngine.DecideInMic(anyMic, micFound, status, feedOpen));

    [Fact]
    public void CableUsersKeepTheirSetupUntilTheyChoose()
    {
        Assert.Equal(Route.Cable, AudioEngine.ChooseRoute(null, true));
        Assert.Equal(Route.InMic, AudioEngine.ChooseRoute(null, false));
        Assert.Equal(Route.InMic, AudioEngine.ChooseRoute(Route.InMic, true));
        Assert.Equal(Route.Cable, AudioEngine.ChooseRoute(Route.Cable, false));
    }

    [Fact]
    public void StartWithoutDevicesDoesNotThrow()
    {
        if (Devices.FindCable(Devices.AllOutputs()) is not null) return; // a real PC with VB-Cable
        using var e = new AudioEngine();
        e.Start(Route.Cable, null, null, null);
        Assert.True(SpinWait.SpinUntil(() => e.State == EngineState.NoCable, 10_000));
        e.Play("x", new float[100]);
        e.StopAll();
    }
}
