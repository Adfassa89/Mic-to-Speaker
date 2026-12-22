using MemeBoard.App;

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

    [Fact]
    public void StartWithoutDevicesDoesNotThrow()
    {
        if (Devices.FindCable(Devices.AllOutputs()) is not null) return; // a real PC with VB-Cable
        using var e = new AudioEngine();
        e.Start(null, null, null);
        Assert.True(SpinWait.SpinUntil(() => e.State == EngineState.NoCable, 10_000));
        e.Play("x", new float[100]);
        e.StopAll();
    }
}
