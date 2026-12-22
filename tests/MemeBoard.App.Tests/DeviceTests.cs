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
