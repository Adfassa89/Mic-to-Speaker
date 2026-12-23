using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using MemeBoard.Core;

namespace MemeBoard.App;

/// <summary>
/// Sends memes to the effect on the user's microphone through a small shared file. It writes
/// only while something plays. The layout must match effect/feed.h.
/// </summary>
public sealed class MemeFeed : IDisposable
{
    /// <summary>Beside the effect, in a folder only administrators can change. The file itself is open to everyone.</summary>
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MemeBoard Microphone Effect");
    public static readonly string FilePath = Path.Combine(Folder, "feed.bin");
    public const int Version = 1, Length = 48000, Header = 16, FileSize = Header + 4 * Length;
    private const int Tail = 4800; // silence after the last sound, so the effect plays the sound to its end

    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _view;
    private readonly Thread _thread;
    private volatile bool _stopping;

    public Mixer Mixer { get; }

    /// <summary>Throws an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> if the effect is not set up.</summary>
    public MemeFeed(string? path = null, Mixer? mixer = null)
    {
        path ??= FilePath;
        Mixer = mixer ?? new Mixer(null);
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            if (stream.Length != FileSize) throw new InvalidDataException("The shared sound file has the wrong size.");
            _file = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: true);
        }
        _view = _file.CreateViewAccessor(0, FileSize);
        if (_view.ReadInt64(8) < 0) _view.Write(8, 0L);
        _view.Write(0, Version);
        _thread = new Thread(Run) { IsBackground = true, Name = "Meme feed", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    public void Dispose()
    {
        _stopping = true;
        _thread.Join();
        _view.Dispose();
        _file.Dispose();
    }

    private void Run()
    {
        var clock = new FeedClock();
        var time = Stopwatch.StartNew();
        var stereo = new float[FeedClock.Most * 2];
        var mono = new float[FeedClock.Most];
        long written = _view.ReadInt64(8);
        int tail = 0;
        while (!_stopping)
        {
            Thread.Sleep(5);
            if (Mixer.IsPlaying) tail = Tail;
            else if (tail <= 0)
            {
                clock.Reset();
                continue;
            }
            int n = clock.Due(time.Elapsed);
            if (n == 0) continue;
            bool playing = Mixer.IsPlaying;
            Mixer.Read(stereo.AsSpan(0, n * 2));
            for (int i = 0; i < n; i++) mono[i] = (stereo[2 * i] + stereo[2 * i + 1]) / 2;
            int first = (int)Math.Min(n, Length - written % Length);
            _view.WriteArray(Header + 4 * (written % Length), mono, 0, first);
            _view.WriteArray(Header, mono, first, n - first);
            written += n;
            Volatile.Write(ref Written, written); // last: this tells the effect that the samples are ready
            if (!playing) tail -= n;
        }
    }

    private unsafe ref long Written
    {
        get
        {
            byte* p = (byte*)_view.SafeMemoryMappedViewHandle.DangerousGetHandle();
            return ref *(long*)(p + _view.PointerOffset + 8);
        }
    }
}
