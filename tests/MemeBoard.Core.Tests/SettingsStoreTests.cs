using MemeBoard.Core;

public class SettingsStoreTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "mb-" + Guid.NewGuid());
    readonly SettingsStore _store;
    public SettingsStoreTests() => _store = new SettingsStore(_dir);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void SettingsRoundTrip()
    {
        var s = new AppSettings
        {
            Sounds = [new("a", "Name", "a.wav", SoundSource.Folder, new HotKey(0x4F, true)), new("b", "b", "b", SoundSource.Added, null)],
            RemovedBuiltIns = ["z"], SoundsFolder = "D:\\Memes", MicId = "m", MemeVolume = 0.3f,
            HearMemes = false, HoldTalkKey = true, TalkKey = new HotKey(0x2F, false),
        };
        _store.Save(s);
        var t = _store.Load();
        Assert.Equal(s.Sounds, t.Sounds);
        Assert.Equal(s.RemovedBuiltIns, t.RemovedBuiltIns);
        Assert.Equal(("D:\\Memes", "m", 0.3f, false, true, s.TalkKey, s.StopKey),
            (t.SoundsFolder, t.MicId, t.MemeVolume, t.HearMemes, t.HoldTalkKey, t.TalkKey, t.StopKey));
    }

    [Fact]
    public void FirstStartGivesDefaults()
    {
        var s = _store.Load();
        Assert.Empty(s.Sounds);
        Assert.Equal(0.7f, s.MemeVolume);
        Assert.Equal(new HotKey(0x52, false), s.StopKey);
    }

    [Theory]
    [InlineData("{oops")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"Sounds\":null}")]
    [InlineData("{\"Sounds\":[null]}")]
    public void DamagedSettingsFallBack(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), content);
        Assert.Empty(_store.Load().Sounds);
        Assert.Equal(content, File.ReadAllText(Path.Combine(_dir, "settings.bad.json")));
    }
}
