using MemeBoard.App.MicSetup;

public class MicSetupTests
{
    [Theory]
    [InlineData(new int[0], null, false, false, MicStatus.NotSetUp)]
    [InlineData(new[] { 7 }, null, false, false, MicStatus.NotSetUp)]
    [InlineData(new[] { 6, 7 }, 6, false, true, MicStatus.Ready)]          // ours beside Microsoft's own effect
    [InlineData(new[] { 1 }, 1, false, true, MicStatus.Ready)]             // ours is never "other software"
    [InlineData(new[] { 6, 7 }, 6, false, false, MicStatus.Outdated)]
    [InlineData(new[] { 6 }, 6, true, true, MicStatus.EnhancementsOff)]
    [InlineData(new int[0], null, true, false, MicStatus.EnhancementsOff)]
    [InlineData(new[] { 15 }, null, false, false, MicStatus.Occupied)]
    [InlineData(new[] { 5, 6, 7 }, null, true, false, MicStatus.Occupied)]
    public void StatusOfAMicrophone(int[] used, int? ourPlace, bool enhancementsOff, bool current, MicStatus expected) =>
        Assert.Equal(expected, Installer.Decide(used, ourPlace, enhancementsOff, current));

    [Fact]
    public void RemovingNeverDeletesTheUsersOwnFiles()
    {
        string folder = Directory.CreateTempSubdirectory("mb-remove-").FullName, ours = Path.Combine(folder, "effect.dll"), theirs = Path.Combine(folder, "my meme.mp3");
        File.WriteAllText(ours, "x");
        File.WriteAllText(theirs, "x");
        Assert.True(Installer.DeleteFile(ours));
        Assert.False(File.Exists(ours));
        Assert.True(File.Exists(theirs));
        File.Delete(theirs);
        Assert.True(Installer.DeleteFile(ours)); // already gone, and now the folder is empty
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void AnUnknownMicrophoneIsNotSetUp() =>
        Assert.Equal(MicStatus.NotSetUp, Installer.Status("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}"));

    [Fact]
    public void TestingAMicrophoneDoesNotBreakTheEngine()
    {
        for (int i = 0; i < 3; i++)
        {
            var heard = Listener.Listen("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}", true, () => { }, TimeSpan.Zero);
            Assert.False(heard.Works);
            using var e = new NAudio.CoreAudioApi.MMDeviceEnumerator(); // threw InvalidCastException
        }
    }

    [Fact]
    public void BuildContainsTheEffect()
    {
        using var s = typeof(Installer).Assembly.GetManifestResourceStream("effect");
        Assert.NotNull(s);
        Assert.True(s.Length > 10_000);
    }
}
