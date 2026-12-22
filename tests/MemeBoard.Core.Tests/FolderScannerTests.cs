using MemeBoard.Core;

public class FolderScannerTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("mb-").FullName;
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
    string Touch(string rel)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "");
        return p;
    }

    [Theory]
    [InlineData(".mp3")] [InlineData(".wav")] [InlineData(".m4a")] [InlineData(".aac")]
    [InlineData(".wma")] [InlineData(".flac")] [InlineData(".ogg")] [InlineData(".MP3")]
    public void SupportsPopularFormats(string ext) => Assert.True(FolderScanner.IsSupported("x" + ext));

    [Fact]
    public void FindsSupportedFilesInSubfolders()
    {
        string a = Touch("a.mp3"), b = Touch("B.WAV"), c = Touch(Path.Combine("sub", "c.ogg"));
        Touch("notes.txt");
        Assert.Equal(new[] { a, b, c }.Order(StringComparer.OrdinalIgnoreCase), FolderScanner.Scan(_dir));
    }

    [Fact]
    public void MissingFolderGivesEmptyList()
    {
        Assert.Empty(FolderScanner.Scan(Path.Combine(_dir, "nope")));
        using var s = new FolderScanner();
        s.Watch(Path.Combine(_dir, "nope"));
        s.Watch(null);
    }

    [Fact]
    public async Task NewFileRaisesChanged()
    {
        using var s = new FolderScanner();
        var got = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Changed += (folder, l) => { if (folder == _dir) got.TrySetResult(l); };
        s.Watch(_dir);
        var p = Touch("new.mp3");
        Assert.Equal([p], await got.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task FolderThatComesBackRaisesChanged()
    {
        var late = Path.Combine(_dir, "usb");
        using var s = new FolderScanner();
        var got = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Changed += (folder, l) => { if (folder == late && l.Count > 0) got.TrySetResult(l); };
        s.Watch(late);
        var p = Touch(Path.Combine("usb", "x.mp3"));
        Assert.Equal([p], await got.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
