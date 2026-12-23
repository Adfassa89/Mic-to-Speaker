using System.Diagnostics;
using System.Runtime.InteropServices;
using MemeBoard.App.MicSetup;
using MemeBoard.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MemeBoard.App;

public enum EngineState { Reconnecting, Running, NoCable, NoMic, MicMissing, MicBlocked, NeedsSetup, NeedsRepair, EnhancementsOff, MicOccupied }

/// <summary>
/// Sends memes to the user's headphones and to Discord. On the InMic route they go to the effect on
/// the user's microphone, and the voice never passes through here. On the Cable route, voice and
/// memes go to VB-Cable. Only one route is open at a time, so memes are never sent twice.
/// One supervisor thread opens and closes every device. When a device stops it is
/// closed and tried again every two seconds, so unplugging a headset is harmless.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private const int LatencyMs = 20;
    private const int MicBufferMs = 60;
    private static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(SoundLoader.SampleRate, 2);

    private sealed record Wanted(Route Route, string? MicId, string? CableId, string? MonitorId);

    /// <summary>One open device. Failed is set by the audio thread and handled by the supervisor.</summary>
    private sealed class Link(string deviceId, MMDevice device, IDisposable stream)
    {
        public readonly string DeviceId = deviceId;
        public volatile bool Failed;
        public void Close()
        {
            try { stream.Dispose(); } catch (Exception e) { Debug.WriteLine(e); }
            try { device.Dispose(); } catch (Exception e) { Debug.WriteLine(e); }
        }
    }

    private readonly MicBuffer _voice = new(SoundLoader.SampleRate * 2 * MicBufferMs / 1000);
    private readonly Mixer _cableMix;
    private readonly Mixer _monitorMix = new(null), _micMix = new(null);
    private readonly AutoResetEvent _wake = new(false);
    private Thread? _supervisor;
    private volatile Wanted? _wanted;
    private volatile bool _stopping;
    private Link? _mic, _cable, _monitor; // changed by the supervisor only
    private MemeFeed? _feed;                  // same
    private volatile Exception? _lastProblem;
    private volatile bool _paused, _allClosed;
    private volatile EngineState _state = EngineState.Reconnecting;
    private volatile bool _cableIsOutput, _headphonesMissing;
    private volatile bool _hearMemes = true;
    private volatile float _level;

    public AudioEngine() => _cableMix = new Mixer(_voice);

    public EngineState State => _state;

    /// <summary>The latest hidden error, for the report a user can copy.</summary>
    public Exception? LastProblem => _lastProblem;

    /// <summary>True when Windows plays all PC sound into the cable, which friends would hear.</summary>
    public bool CableIsWindowsOutput => _cableIsOutput;

    /// <summary>True when the user can't hear memes because the chosen headphones are not connected.</summary>
    public bool HeadphonesMissing => _headphonesMissing;

    /// <summary>Raised on a background thread.</summary>
    public event Action? StateChanged;

    /// <summary>Loudest voice level since the last call, from 0 to 1.</summary>
    public float TakeVoiceLevel()
    {
        float level = _level;
        _level = 0;
        return level;
    }

    public bool HearMemes
    {
        get => _hearMemes;
        set
        {
            _hearMemes = value;
            if (!value) _monitorMix.StopAll();
        }
    }

    public float MemeVolume
    {
        get => _cableMix.MemeVolume;
        set => _cableMix.MemeVolume = _monitorMix.MemeVolume = _micMix.MemeVolume = value;
    }

    public bool IsPlaying => _cableMix.IsPlaying || _monitorMix.IsPlaying || _micMix.IsPlaying;

    /// <summary>Chooses the devices. Null means "pick a sensible one". Call again to change them.</summary>
    public void Start(Route route, string? micId, string? cableId, string? monitorId)
    {
        _wanted = new Wanted(route, micId, cableId, monitorId);
        if (_supervisor is null)
        {
            _supervisor = new Thread(Supervise) { IsBackground = true, Name = "Audio supervisor" };
            _supervisor.Start();
        }
        _wake.Set();
    }

    /// <summary>Lets go of every device and file, because microphone setup restarts Windows' sound. False if that took too long.</summary>
    public Task<bool> Pause()
    {
        _allClosed = false;
        _paused = true;
        _wake.Set();
        return Task.Run(() => SpinWait.SpinUntil(() => _allClosed, TimeSpan.FromSeconds(10)));
    }

    public void Resume()
    {
        _paused = false;
        _wake.Set();
    }

    public void Play(string id, float[] samples)
    {
        // A sound sent to a closed device would never finish.
        if (Volatile.Read(ref _cable) is not null) _cableMix.Play(id, samples);
        if (Volatile.Read(ref _feed) is not null) _micMix.Play(id, samples);
        if (Volatile.Read(ref _monitor) is not null && _hearMemes) _monitorMix.Play(id, samples);
    }

    public void StopAll()
    {
        _cableMix.StopAll();
        _monitorMix.StopAll();
        _micMix.StopAll();
    }

    public void Dispose()
    {
        _stopping = true;
        _wake.Set();
        _supervisor?.Join(TimeSpan.FromSeconds(3));
    }

    private void Supervise()
    {
        while (!_stopping)
        {
            if (_paused)
            {
                CloseAll();
                _allClosed = true;
                _wake.WaitOne();
                continue;
            }
            try { Refresh(_wanted!); }
            catch (Exception e) { _lastProblem = e; } // tried again in two seconds
            _wake.WaitOne(TimeSpan.FromSeconds(2));
        }
        CloseAll();
    }

    private void CloseAll()
    {
        Close(ref _mic);
        Close(ref _cable);
        Close(ref _monitor);
        CloseFeed();
        StopAll();
    }

    private void CloseFeed()
    {
        var old = _feed;
        Volatile.Write(ref _feed, null);
        old?.Dispose();
        _micMix.StopAll();
    }

    private void Refresh(Wanted w)
    {
        var mics = Devices.Mics();
        var allOutputs = Devices.AllOutputs();
        var outputs = allOutputs.FindAll(d => !Devices.IsVirtualCable(d.Name));

        var defaultOutput = Devices.DefaultOutput();

        string? cable = Choose(w.CableId, allOutputs, null) ?? Devices.FindCable(allOutputs)?.Id;
        string? mic = w.MicId is null ? Devices.PickMic(mics, Devices.DefaultMics())?.Id : Choose(w.MicId, mics, null);
        string? monitor = w.MonitorId is null ? Choose(null, outputs, defaultOutput) : Choose(w.MonitorId, outputs, null);

        if (w.Route == Route.InMic)
        {
            Close(ref _mic);
            Close(ref _cable);
            _cableMix.StopAll();
            _voice.Clear();
            if (w.MicId is not null) mic = Choose(w.MicId, Devices.AllMics(), null); // nothing is recorded here, so any microphone is safe
            var status = mic is null ? MicStatus.NotSetUp : Installer.Status(mic);
            if (status != MicStatus.Ready) CloseFeed();
            else if (_feed is null)
                try { Volatile.Write(ref _feed, new MemeFeed(mixer: _micMix)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { _lastProblem = e; } // tried again in two seconds
            Sync(ref _monitor, monitor, id => OpenOutput(id, _monitorMix), _monitorMix.StopAll);
            SetState(DecideInMic(mics.Count > 0 || mic is not null, mic is not null, status, _feed is not null), cableIsOutput: false, headphonesMissing: monitor is null);
            return;
        }
        CloseFeed();

        // Voice must never go to the user's own speakers, so only a virtual cable is accepted.
        if (cable is not null && !allOutputs.Exists(d => d.Id == cable && Devices.IsVirtualCable(d.Name))) cable = null;

        Sync(ref _cable, cable, id => OpenOutput(id, _cableMix), _cableMix.StopAll);
        var micProblem = Sync(ref _mic, mic, OpenMic, _voice.Clear);
        Sync(ref _monitor, monitor, id => OpenOutput(id, _monitorMix), _monitorMix.StopAll);

        SetState(Decide(cable is not null, _cable is not null, mics.Count > 0, mic is not null, _mic is not null, IsBlocked(micProblem)),
            cableIsOutput: defaultOutput is not null && Devices.IsVirtualCable(defaultOutput.Name),
            headphonesMissing: monitor is null);
    }

    /// <summary>The most important thing to tell the user.</summary>
    public static EngineState Decide(bool cableFound, bool cableOpen, bool anyMic, bool micFound, bool micOpen, bool micBlocked) =>
        !cableFound ? EngineState.NoCable
        : !anyMic ? EngineState.NoMic
        : !micFound ? EngineState.MicMissing
        : micBlocked ? EngineState.MicBlocked
        : cableOpen && micOpen ? EngineState.Running
        : EngineState.Reconnecting;

    public static EngineState DecideInMic(bool anyMic, bool micFound, MicStatus status, bool feedOpen) =>
        !anyMic ? EngineState.NoMic
        : !micFound ? EngineState.MicMissing
        : status switch
        {
            MicStatus.NotSetUp => EngineState.NeedsSetup,
            MicStatus.Outdated => EngineState.NeedsRepair,
            MicStatus.EnhancementsOff => EngineState.EnhancementsOff,
            MicStatus.Occupied => EngineState.MicOccupied,
            _ => feedOpen ? EngineState.Running : EngineState.Reconnecting,
        };

    /// <summary>Someone who already uses VB-Cable keeps a working setup until they choose.</summary>
    public static Route ChooseRoute(Route? saved, bool cableInstalled) => saved ?? (cableInstalled ? Route.Cable : Route.InMic);

    /// <summary>Windows' privacy settings answer "access denied".</summary>
    private static bool IsBlocked(Exception? e) => e is UnauthorizedAccessException || e?.HResult == unchecked((int)0x80070005);

    /// <summary>The wanted device if present, else the Windows default, else the first one.</summary>
    private static string? Choose(string? wantedId, List<AudioDevice> present, AudioDevice? windowsDefault)
    {
        if (wantedId is not null) return present.Find(d => d.Id == wantedId)?.Id;
        if (windowsDefault is null) return present.Count > 0 ? present[0].Id : null;
        return (present.Find(d => d.Id == windowsDefault.Id) ?? present.FirstOrDefault())?.Id;
    }

    /// <summary>Opens or closes a device as needed. Returns why it could not be opened, if so.</summary>
    private static Exception? Sync(ref Link? link, string? deviceId, Func<string, Link> open, Action onClosed)
    {
        if (link is not null && (link.Failed || link.DeviceId != deviceId)) Close(ref link);
        if (link is null) onClosed(); // also clears a sound that started just as the device closed
        if (link is null && deviceId is not null)
        {
            try { link = open(deviceId); }
            catch (Exception e) { return e; } // busy, blocked or just unplugged; tried again in two seconds
        }
        return null;
    }

    private static void Close(ref Link? link)
    {
        var old = link;
        link = null;
        old?.Close();
    }

    private Link OpenOutput(string id, Mixer mixer)
    {
        var device = Devices.Open(id);
        WasapiOut? stream = null;
        try
        {
            stream = new WasapiOut(device, AudioClientShareMode.Shared, true, LatencyMs);
            var link = new Link(id, device, stream);
            stream.PlaybackStopped += (_, _) => Fail(link);
            stream.Init(new MixerSource(mixer));
            stream.Play();
            return link;
        }
        catch
        {
            stream?.Dispose();
            device.Dispose();
            throw;
        }
    }

    private Link OpenMic(string id)
    {
        var device = Devices.Open(id);
        try
        {
            Link? link = null;
            bool endedEarly = false;
            var gate = new Lock();
            var stream = new MicCapture(device, Format, LatencyMs, OnVoice, ended: () =>
            {
                lock (gate)
                {
                    endedEarly = true;
                    if (link is not null) Fail(link);
                }
            });
            lock (gate)
            {
                link = new Link(id, device, stream);
                if (endedEarly) Fail(link);
            }
            return link;
        }
        catch
        {
            device.Dispose();
            throw;
        }
    }

    private void OnVoice(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (float x in samples) peak = Math.Max(peak, Math.Abs(x));
        if (peak > _level) _level = Math.Min(peak, 1f);
        _voice.Write(samples);
    }

    private void Fail(Link link)
    {
        link.Failed = true;
        _wake.Set();
    }

    private void SetState(EngineState state, bool cableIsOutput, bool headphonesMissing)
    {
        if (_state == state && _cableIsOutput == cableIsOutput && _headphonesMissing == headphonesMissing) return;
        _state = state;
        _cableIsOutput = cableIsOutput;
        _headphonesMissing = headphonesMissing;
        StateChanged?.Invoke();
    }

    /// <summary>Lets a Windows output device pull sound from a mixer. It never ends, only goes silent.</summary>
    private sealed class MixerSource(Mixer mixer) : IWaveProvider
    {
        public WaveFormat WaveFormat => Format;

        public int Read(byte[] buffer, int offset, int count)
        {
            mixer.Read(MemoryMarshal.Cast<byte, float>(buffer.AsSpan(offset, count)));
            return count;
        }
    }
}
