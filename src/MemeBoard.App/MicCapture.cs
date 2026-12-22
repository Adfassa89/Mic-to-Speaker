using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MemeBoard.App;

/// <summary>
/// Records a microphone. NAudio's own WasapiCapture can crash the whole program when a
/// headset is unplugged (NAudio issue 772), so here every failure ends in <c>ended</c>.
/// </summary>
public sealed class MicCapture : IDisposable
{
    public delegate void SamplesHandler(ReadOnlySpan<float> samples);

    private readonly AudioClient _client;
    private readonly AudioCaptureClient _capture;
    private readonly AutoResetEvent _ready = new(false);
    private readonly SamplesHandler _onSamples;
    private readonly Action _ended;
    private readonly int _channels;
    private readonly Thread _thread;
    private float[] _block = [];
    private volatile bool _stopping;

    /// <param name="format">32-bit float; Windows converts from the microphone's own format.</param>
    /// <param name="ended">Called once on the recording thread when it stops for any reason.</param>
    public MicCapture(MMDevice device, WaveFormat format, int latencyMs, SamplesHandler onSamples, Action ended)
    {
        _onSamples = onSamples;
        _ended = ended;
        _channels = format.Channels;
        _client = device.AudioClient;
        try
        {
            _client.Initialize(AudioClientShareMode.Shared,
                AudioClientStreamFlags.EventCallback | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality,
                latencyMs * 10_000L, 0, format, Guid.Empty);
            _client.SetEventHandle(_ready.SafeWaitHandle.DangerousGetHandle());
            _capture = _client.AudioCaptureClient;
            _client.Start();
        }
        catch
        {
            _client.Dispose();
            throw;
        }
        _thread = new Thread(Run) { IsBackground = true, Name = "Microphone", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    public void Dispose()
    {
        _stopping = true;
        _ready.Set();
        if (!_thread.Join(TimeSpan.FromSeconds(2))) return; // a stuck driver; leave it rather than hang
        _client.Dispose();
        _ready.Dispose();
    }

    private void Run()
    {
        try
        {
            while (!_stopping)
            {
                _ready.WaitOne(500); // on a dead device the wait times out and the next call throws
                while (!_stopping && _capture.GetNextPacketSize() > 0) ReadPacket();
            }
            _client.Stop();
        }
        catch (Exception e) { Debug.WriteLine(e); }
        finally { _ended(); }
    }

    private void ReadPacket()
    {
        nint data = _capture.GetBuffer(out int frames, out var flags);
        int n = frames * _channels;
        if (_block.Length < n) _block = new float[n];
        if ((flags & AudioClientBufferFlags.Silent) != 0) Array.Clear(_block, 0, n);
        else Marshal.Copy(data, _block, 0, n);
        _capture.ReleaseBuffer(frames);
        _onSamples(_block.AsSpan(0, n));
    }
}
