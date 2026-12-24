using System.Diagnostics;
using System.Text;
using MemeBoard.App;
using MemeBoard.App.MicSetup;
using MemeBoard.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Xunit.Abstractions;

/// <summary>
/// Sends real sound through a real VB-Cable. Runs only where MEMEBOARD_LIVE_AUDIO=1,
/// which is a GitHub machine that has VB-Cable and may stop Windows audio.
/// </summary>
public class LiveAudioTests(ITestOutputHelper output)
{
    static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
    static bool Off => Environment.GetEnvironmentVariable("MEMEBOARD_LIVE_AUDIO") != "1";

    static float[] Tone(double seconds, float pitch = 1) =>
        [.. Enumerable.Range(0, (int)(48000 * seconds)).SelectMany(i => { float x = 0.5f * MathF.Sin(i * 0.0576f * pitch); return new[] { x, x }; })];

    static MMDevice CableOutput()
    {
        using var e = new MMDeviceEnumerator();
        return e.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).First(d => Devices.IsVirtualCable(d.FriendlyName));
    }

    void SwitchWindowsAudio(string verb)
    {
        // The cable itself cannot be removed while in use, but without this service every open device dies.
        string script = $"$ErrorActionPreference = 'Stop'; {verb}-Service audiosrv{(verb == "Stop" ? " -Force" : "")}";
        using var p = Process.Start(new ProcessStartInfo("powershell", ["-NoProfile", "-Command", script]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        string text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        output.WriteLine($"{verb}: exit {p.ExitCode} {text}");
        Assert.True(p.ExitCode == 0, $"Could not {verb} Windows audio: {text}");
    }

    /// <summary>Plays a tone until Discord's side of the cable hears it. Returns the delay in ms.</summary>
    double PlayUntilHeard(AudioEngine engine, out float loudest)
    {
        float peak = 0;
        long heardAt = 0, opened = Stopwatch.GetTimestamp(), lastLoud = 0;
        using var device = CableOutput();
        using var mic = new MicCapture(device, Format, 20, s =>
        {
            foreach (float x in s)
            {
                peak = Math.Max(peak, Math.Abs(x));
                if (Math.Abs(x) > 0.05f) lastLoud = Stopwatch.GetTimestamp();
                if (heardAt == 0 && Math.Abs(x) > 0.05f) heardAt = Stopwatch.GetTimestamp();
            }
        }, () => { });
        Thread.Sleep(500); // after a cut-off the cable first gives out what was left inside it
        output.WriteLine(lastLoud == 0 ? "No leftover sound" : $"Leftover sound for {Stopwatch.GetElapsedTime(opened, lastLoud).TotalMilliseconds:0} ms");
        heardAt = 0;
        peak = 0;
        Thread.Sleep(1000);
        Assert.Equal(0, heardAt); // silent before the key press, so no earlier sound is still playing
        long start = Stopwatch.GetTimestamp();
        engine.Play("tone", Tone(0.5));
        SpinWait.SpinUntil(() => !engine.IsPlaying, 5000);
        Thread.Sleep(300);
        loudest = peak;
        Assert.True(heardAt != 0, "Nothing came out of the cable.");
        return Stopwatch.GetElapsedTime(start, heardAt).TotalMilliseconds;
    }

    /// <summary>The cable's output stands in for a real microphone here.</summary>
    [Fact]
    public async Task MemeReachesTheMicrophoneThroughTheEffect()
    {
        if (Off) return;
        string id;
        using (var d = CableOutput()) id = d.ID;
        var report = new StringBuilder();
        Assert.True(Installer.Attach(Microphones.Connected().Find(m => m.EndpointId == id)!, report), report.ToString());
        try
        {
            using (var engine = new AudioEngine { MemeVolume = 1f })
            {
                engine.Start(Route.InMic, id, null, null);
                Assert.True(SpinWait.SpinUntil(() => engine.State == EngineState.Running, 10_000), $"State is {engine.State}. {engine.LastProblem}");
                double delay = PlayUntilHeard(engine, out float loudest);
                output.WriteLine($"In the microphone: delay {delay:0} ms, loudest {loudest:0.00}");
                Assert.InRange(loudest, 0.3f, 0.7f);
                Assert.InRange(delay, 0, 250);

                // Two sounds at once, then Stop all.
                float peak = 0;
                using var device = CableOutput();
                using (new MicCapture(device, Format, 20, s => { foreach (float x in s) peak = Math.Max(peak, Math.Abs(x)); }, () => { }))
                {
                    float[] low = Tone(5), high = Tone(5, 1.27f); // two equal tones could cancel each other out
                    for (int round = 0; round < 10; round++)
                    {
                        engine.Play("a", low);
                        engine.Play("b", high);
                        Thread.Sleep(500);
                        Assert.InRange(peak, 0.75f, 1f);
                        engine.StopAll();
                        Thread.Sleep(150);
                        peak = 0;
                        Thread.Sleep(250);
                        Assert.Equal(0, peak);
                    }

                    // Setup closes everything and opens it again.
                    Assert.True(await engine.Pause());
                    engine.Play("ignored", Tone(1));
                    Assert.False(engine.IsPlaying);
                    engine.Resume();
                    Assert.True(SpinWait.SpinUntil(() => { engine.Play("c", Tone(5)); Thread.Sleep(200); return peak > 0.3f; }, 10_000));

                    // Closing MemeBoard in the middle of a sound: the recording goes on, the sound ends.
                    engine.Dispose();
                    Thread.Sleep(200);
                    peak = 0;
                    Thread.Sleep(500);
                    Assert.Equal(0, peak);
                }
            }
        }
        finally { Installer.Remove(report); }
        Assert.Equal(MicStatus.NotSetUp, Installer.Status(id));
        output.WriteLine(report.ToString());
    }

    [Fact]
    public void MemeReachesTheVirtualMicrophoneAndSurvivesLosingEveryDevice()
    {
        if (Off) return;
        using var engine = new AudioEngine { MemeVolume = 1f };
        engine.Start(MemeBoard.Core.Route.Cable, null, null, null);
        Thread.Sleep(3000);
        Assert.NotEqual(EngineState.NoCable, engine.State);

        double delay = PlayUntilHeard(engine, out float loudest);
        output.WriteLine($"Delay {delay:0} ms, loudest {loudest:0.00}");
        Assert.InRange(loudest, 0.3f, 0.7f);
        Assert.InRange(delay, 0, 250);

        // Lose every device while recording and playing.
        int ended = 0;
        var device = CableOutput();
        var mic = new MicCapture(device, Format, 20, _ => { }, () => Interlocked.Increment(ref ended));
        engine.Play("tone", Tone(20));
        Thread.Sleep(500);
        SwitchWindowsAudio("Stop");
        Assert.True(SpinWait.SpinUntil(() => ended == 1, 10_000), "The recording did not notice.");
        Assert.True(SpinWait.SpinUntil(() => engine.State == EngineState.NoCable, 10_000), $"State is {engine.State}.");
        Assert.True(SpinWait.SpinUntil(() => !engine.IsPlaying, 5_000), "The sound got stuck.");
        mic.Dispose();
        device.Dispose();

        SwitchWindowsAudio("Start");
        Assert.True(SpinWait.SpinUntil(() => engine.State != EngineState.NoCable, 20_000), "The cable did not come back.");
        Thread.Sleep(3000);
        output.WriteLine($"After replug: delay {PlayUntilHeard(engine, out _):0} ms");
    }
}
