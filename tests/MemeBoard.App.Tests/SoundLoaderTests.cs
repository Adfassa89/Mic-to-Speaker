using MemeBoard.App;

public class SoundLoaderTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("mb-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    const string NotASound = "This file isn't a sound I can play. Try an MP3, WAV, M4A, AAC, WMA, FLAC or OGG.";
    const string TooLong = "This sound is longer than 60 seconds. Please use a shorter one.";

    [Theory]
    [InlineData("mp3")] [InlineData("wav")] [InlineData("m4a")] [InlineData("aac")]
    [InlineData("wma")] [InlineData("flac")] [InlineData("ogg")]
    public void LoadsEverySupportedFormat(string ext)
    {
        var s = SoundLoader.Load(Asset("tone." + ext));
        Assert.InRange(s.Length, 86_400, 105_600); // 1 s at 48 kHz stereo, plus encoder padding
        Assert.Equal(0, s.Length % 2);
        Assert.Equal(0.8f, s.Max(Math.Abs), 2);
        Assert.Equal(s[s.Length / 2 / 2 * 2], s[s.Length / 2 / 2 * 2 + 1]); // mono reaches both ears
    }

    [Theory]
    [InlineData("broken.mp3", NotASound)]
    [InlineData("empty.mp3", NotASound)]
    [InlineData("long.mp3", TooLong)]
    public void RejectsUnusableFiles(string file, string message)
    {
        Assert.Equal(message, Assert.Throws<SoundLoadException>(() => SoundLoader.Load(Asset(file))).Message);
        Assert.Throws<SoundLoadException>(() => SoundLoader.Import(Asset(file), _dir));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void MissingFileSaysSo() =>
        Assert.Equal("I can't find this file any more.", Assert.Throws<SoundLoadException>(() => SoundLoader.Load(Asset("nope.mp3"))).Message);

    [Fact]
    public void ImportNeverOverwrites()
    {
        Assert.Equal("tone.mp3", SoundLoader.Import(Asset("tone.mp3"), _dir));
        Assert.Equal("tone (2).mp3", SoundLoader.Import(Asset("tone.mp3"), _dir));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void LoadsAllBuiltIns()
    {
        Assert.Equal(15, BuiltInSounds.All.Count);
        Assert.All(BuiltInSounds.All, b => Assert.NotEmpty(SoundLoader.LoadBuiltIn(b.Id)));
        Assert.Equal(9, BuiltInSounds.All.Count(b => b.Key is not null));
    }
}
