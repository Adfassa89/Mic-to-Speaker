using System.IO.MemoryMappedFiles;

namespace MicTrial;

/// <summary>Hands sounds to the effect through a small shared file. Must match effect/shared.h.</summary>
public static class SharedSound
{
    public const string Folder = @"C:\ProgramData\MemeBoardTrial";
    public const string FilePath = Folder + @"\shared.bin";
    public const int MaxSamples = 96000, FileSize = 8 + 4 * MaxSamples;

    public static void Play(float[] mono)
    {
        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        using var file = MemoryMappedFile.CreateFromFile(stream, null, FileSize, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: true);
        using var view = file.CreateViewAccessor();
        int n = Math.Min(mono.Length, MaxSamples);
        view.WriteArray(8, mono, 0, n);
        view.Write(4, n);
        Thread.MemoryBarrier(); // the counter must change last: it tells the effect the sound is ready
        view.Write(0, view.ReadInt32(0) + 1);
    }

    /// <summary>MemeBoard's own "Holy shit" sound: 16-bit stereo at 48 kHz after a 44-byte header.</summary>
    public static float[] HolyShit()
    {
        using var s = new BinaryReader(typeof(SharedSound).Assembly.GetManifestResourceStream("holy-shit")!);
        s.ReadBytes(44);
        var mono = new float[(s.BaseStream.Length - 44) / 4];
        for (int i = 0; i < mono.Length; i++)
        {
            mono[i] = s.ReadInt16() / 32768f;
            s.ReadInt16();
        }
        return mono;
    }
}
