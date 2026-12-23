using System.Diagnostics;
using System.Runtime.InteropServices;
using MemeBoard.Core;

namespace MemeBoard.App.MicSetup;

/// <param name="Problem">Why nothing could be recorded, or null.</param>
public sealed record Hearing(string? Problem, double Before, double After)
{
    public bool Works => Problem is null;
    public bool Beep => Works && Tone.Heard(Before, After);
    public override string ToString() => Problem ?? $"{(Beep ? "beep heard" : "no beep")} (before {Before:0.000}, after {After:0.000})";
}

/// <summary>Records a microphone the way another app would, to learn what that app hears.</summary>
public static class Listener
{
    /// <param name="voiceChat">Record as a voice-chat app does. Windows may treat those differently.</param>
    /// <param name="playBeep">Called once the recording runs.</param>
    public static Hearing Listen(string endpointId, bool voiceChat, Action playBeep, TimeSpan? wait = null)
    {
        // After Windows' sound service restarts, a microphone can take a few seconds to return.
        var patience = Stopwatch.StartNew();
        while (true)
        {
            try { return Record(endpointId, voiceChat, playBeep); }
            catch (UnauthorizedAccessException) { return new Hearing("Windows' privacy settings block desktop apps from using the microphone", 0, 0); }
            catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or FileNotFoundException)
            {
                if (patience.Elapsed > (wait ?? TimeSpan.FromSeconds(8))) return new Hearing($"the microphone could not be opened (0x{e.HResult:X8})", 0, 0);
                Thread.Sleep(500);
            }
        }
    }

    private static Hearing Record(string endpointId, bool voiceChat, Action playBeep)
    {
        var devices = PrivateDeviceList();
        IMMDevice device;
        try { devices.GetDevice(endpointId, out device); }
        finally { Marshal.FinalReleaseComObject(devices); }
        var clientId = typeof(IAudioClient2).GUID;
        device.Activate(ref clientId, 23, 0, out var o);
        var client = (IAudioClient2)o;
        try
        {
            var properties = new ClientProperties { Size = 16, Category = voiceChat ? 3 : 0 };
            client.SetClientProperties(ref properties);
            var format = new WaveFormat { Tag = 3, Channels = 2, Rate = Tone.Rate, BytesPerSecond = Tone.Rate * 8, Align = 8, Bits = 32 };
            const uint convert = 0x80000000 | 0x08000000;
            client.Initialize(0, convert, 2_000_000, 0, ref format, 0);
            var captureId = typeof(IAudioCaptureClient).GUID;
            client.GetService(ref captureId, out o);
            var capture = (IAudioCaptureClient)o;
            client.Start();
            var heard = Collect(capture, playBeep, out int beepAt);
            client.Stop();
            if (beepAt < 0) return new Hearing("the microphone opened but sent no sound", 0, 0);

            const int half = Tone.Rate / 2, step = Tone.Rate / 10;
            double after = 0;
            for (int i = beepAt; i + half <= heard.Count; i += step) after = Math.Max(after, Tone.Level(heard, i, half));
            return new Hearing(null, Tone.Level(heard, beepAt - half, half), after);
        }
        finally { Marshal.FinalReleaseComObject(client); }
    }

    /// <summary>Records 1.2 s, plays the beep, then records 1.2 s more. beepAt is -1 if no sound came.</summary>
    private static List<float> Collect(IAudioCaptureClient capture, Action playBeep, out int beepAt)
    {
        const int part = Tone.Rate * 12 / 10;
        var heard = new List<float>(part * 3);
        var pair = new float[Tone.Rate * 2];
        beepAt = -1;
        for (var time = Stopwatch.StartNew(); time.Elapsed < TimeSpan.FromSeconds(9); Thread.Sleep(5))
        {
            for (capture.GetNextPacketSize(out uint size); size > 0; capture.GetNextPacketSize(out size))
            {
                capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out _);
                int n = (int)Math.Min(frames, Tone.Rate);
                if ((flags & 2) != 0) Array.Clear(pair, 0, n * 2); // marked as silence
                else Marshal.Copy(data, pair, 0, n * 2);
                for (int i = 0; i < n; i++) heard.Add(pair[2 * i]);
                capture.ReleaseBuffer(frames);
            }
            if (beepAt < 0 && heard.Count >= part)
            {
                beepAt = heard.Count;
                playBeep();
            }
            if (beepAt >= 0 && heard.Count >= beepAt + part) break;
        }
        return heard;
    }

    // ---- Windows' own audio interfaces. The order of the methods is fixed by Windows. ----

    [StructLayout(LayoutKind.Sequential)]
    private struct ClientProperties { public uint Size; public int Offload, Category, Options; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat { public ushort Tag, Channels; public int Rate, BytesPerSecond; public ushort Align, Bits, Extra; }

    /// <summary>
    /// Windows hands every caller the same device list object, and .NET ties it to the first class that
    /// asked. NAudio needs its own class there, so this one must stay out of .NET's shared cache.
    /// </summary>
    private static IMMDeviceEnumerator PrivateDeviceList()
    {
        Guid clsid = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), iid = typeof(IMMDeviceEnumerator).GUID;
        Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, 0, 23, ref iid, out nint pointer));
        try { return (IMMDeviceEnumerator)Marshal.GetUniqueObjectForIUnknown(pointer); }
        finally { Marshal.Release(pointer); }
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid clsid, nint outer, uint context, ref Guid iid, out nint instance);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int states, out nint devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid id, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object client);
    }

    [ComImport, Guid("726778CD-F60A-4EDA-82DE-E47610CD78AA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient2
    {
        void Initialize(int shareMode, uint flags, long buffer, long period, ref WaveFormat format, nint session);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        void IsFormatSupported(int shareMode, ref WaveFormat format, out nint closest);
        void GetMixFormat(out nint format);
        void GetDevicePeriod(out long normal, out long minimum);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(nint handle);
        void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        void IsOffloadCapable(int category, out int capable);
        void SetClientProperties(ref ClientProperties properties);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        void GetBuffer(out nint data, out uint frames, out uint flags, out ulong position, out ulong time);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }
}
