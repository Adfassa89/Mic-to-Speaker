using MemeBoard.Core;

public class SoundLibraryTests
{
    static readonly HotKey Num1 = new(0x4F, false), Num2 = new(0x50, false);
    static SoundEntry BuiltIn(string id, HotKey? key = null) => new(id, id, id + ".wav", SoundSource.BuiltIn, key);

    readonly AppSettings _s = new();
    readonly SoundLibrary _lib;
    public SoundLibraryTests() => _lib = new SoundLibrary(_s);

    SoundEntry Get(string id) => _s.Sounds.Single(x => x.Id == id);

    [Fact]
    public void AssigningUsedKeyMovesIt()
    {
        _lib.MergeBuiltIns([BuiltIn("a", Num1), BuiltIn("b")]);
        _lib.Assign("b", Num1);
        Assert.Null(Get("a").Key);
        Assert.Equal(Num1, Get("b").Key);
    }

    [Fact]
    public void AssigningStopKeyIsRejected()
    {
        _lib.MergeBuiltIns([BuiltIn("a", Num1)]);
        var e = Assert.Throws<InvalidOperationException>(() => _lib.Assign("a", _s.StopKey));
        Assert.Equal("This key is already used for Stop all.", e.Message);
        Assert.Equal(Num1, Get("a").Key);
    }

    [Fact]
    public void AssigningTalkKeyIsRejected()
    {
        _lib.MergeBuiltIns([BuiltIn("a")]);
        _lib.SetTalkKey(Num2);
        var e = Assert.Throws<InvalidOperationException>(() => _lib.Assign("a", Num2));
        Assert.Equal("This key is already your talk key.", e.Message);
    }

    [Fact]
    public void SettingTalkKeyFreesItFromSounds()
    {
        _lib.MergeBuiltIns([BuiltIn("a", Num1)]);
        _lib.SetTalkKey(Num1);
        Assert.Null(Get("a").Key);
        Assert.Throws<InvalidOperationException>(() => _lib.SetTalkKey(_s.StopKey));
        Assert.Equal(Num1, _s.TalkKey);
    }

    [Fact]
    public void StopKeyCanBeChanged()
    {
        _lib.MergeBuiltIns([BuiltIn("a", Num1)]);
        _lib.SetTalkKey(Num2);
        _lib.SetStopKey(Num1);
        Assert.Equal(Num1, _s.StopKey);
        Assert.Null(Get("a").Key);
        var e = Assert.Throws<InvalidOperationException>(() => _lib.SetStopKey(Num2));
        Assert.Equal("This key is already your talk key.", e.Message);
    }

    [Fact]
    public void MergeKeepsUserChanges()
    {
        SoundEntry[] builtIns = [BuiltIn("a", Num1), BuiltIn("b"), BuiltIn("c")];
        _lib.MergeBuiltIns(builtIns);
        _lib.Rename("a", "My name");
        _lib.Assign("a", Num2);
        _lib.Remove("b");
        _lib.MergeBuiltIns(builtIns);
        Assert.Equal(["a", "c"], _s.Sounds.Select(x => x.Id));
        Assert.Equal("My name", Get("a").Name);
        Assert.Equal(Num2, Get("a").Key);
    }

    [Fact]
    public void NewBuiltInDoesNotStealAUsersKey()
    {
        _lib.MergeBuiltIns([BuiltIn("a")]);
        _lib.Assign("a", Num1);
        _lib.MergeBuiltIns([BuiltIn("a"), BuiltIn("new", Num1)]);
        Assert.Equal(Num1, Get("a").Key);
        Assert.Null(Get("new").Key);
    }

    [Fact]
    public void AddedSoundsGetDifferentIds()
    {
        var x = _lib.Add("x", "x.mp3");
        var y = _lib.Add("x", "x (2).mp3");
        Assert.NotEqual(x.Id, y.Id);
        Assert.Equal(SoundSource.Added, x.Source);
        Assert.Equal(2, _s.Sounds.Count);
    }

    // --- the user's own folder ---

    static string P(string name) => Path.Combine(Path.GetTempPath(), "memes", name);
    SoundEntry ByName(string name) => _s.Sounds.Single(x => x.Name == name);

    [Fact]
    public void SyncAddsFilesNamedWithoutExtension()
    {
        _lib.SyncFolder([P("bruh.mp3")]);
        var e = Assert.Single(_s.Sounds);
        Assert.Equal("bruh", e.Name);
        Assert.Equal(P("bruh.mp3"), e.FileName);
        Assert.Equal(SoundSource.Folder, e.Source);
    }

    [Fact]
    public void SyncKeepsKeysAndNames()
    {
        _lib.SyncFolder([P("bruh.mp3")]);
        _lib.Rename(ByName("bruh").Id, "Bruh!!");
        _lib.Assign(ByName("Bruh!!").Id, Num1);
        _lib.SyncFolder([P("bruh.mp3")]);
        Assert.Equal(Num1, ByName("Bruh!!").Key);
        Assert.Single(_s.Sounds);
    }

    [Fact]
    public void VanishedKeyedFileIsMissingThenReturns()
    {
        _lib.SyncFolder([P("keyed.mp3"), P("plain.mp3")]);
        _lib.Assign(ByName("keyed").Id, Num1);
        _lib.SyncFolder([]);
        var e = Assert.Single(_s.Sounds);
        Assert.True(e.Missing);
        Assert.Equal(Num1, e.Key);
        _lib.SyncFolder([P("keyed.mp3")]);
        Assert.False(Assert.Single(_s.Sounds).Missing);
        Assert.Equal(Num1, _s.Sounds[0].Key);
    }

    [Fact]
    public void SyncLeavesOtherSourcesAlone()
    {
        _lib.MergeBuiltIns([BuiltIn("a", Num1)]);
        _lib.Add("mine", "mine.wav");
        var before = _s.Sounds.ToList();
        _lib.SyncFolder([P("x.wav")]);
        _lib.SyncFolder([]);
        Assert.Equal(before, _s.Sounds);
    }

    [Fact]
    public void RemovingFolderSoundOnlyResetsIt()
    {
        _lib.SyncFolder([P("bruh.mp3")]);
        var id = _s.Sounds[0].Id;
        _lib.Rename(id, "other");
        _lib.Assign(id, Num1);
        _lib.Remove(id);
        Assert.Equal("bruh", Get(id).Name);
        Assert.Null(Get(id).Key);
    }
}
