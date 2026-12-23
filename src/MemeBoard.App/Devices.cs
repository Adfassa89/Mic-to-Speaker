using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace MemeBoard.App;

public sealed record AudioDevice(string Id, string Name);

public static class Devices
{
    /// <summary>Real microphones. The cable is left out because recording it would loop the sound back.</summary>
    public static List<AudioDevice> Mics() => [.. AllMics().Where(d => !IsVirtualCable(d.Name))];

    public static List<AudioDevice> AllMics() => List(DataFlow.Capture);

    /// <summary>Real speakers and headphones.</summary>
    public static List<AudioDevice> Outputs() => [.. AllOutputs().Where(d => !IsVirtualCable(d.Name))];

    public static List<AudioDevice> AllOutputs() => List(DataFlow.Render);

    public static bool IsVirtualCable(string name) =>
        name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) || name.StartsWith("CABLE", StringComparison.OrdinalIgnoreCase);

    public static AudioDevice? FindCable(IEnumerable<AudioDevice> outputs) =>
        outputs.Where(d => IsVirtualCable(d.Name))
            .OrderByDescending(d => d.Name.StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();

    /// <summary>Windows' default microphones, the one for calls first.</summary>
    public static List<AudioDevice> DefaultMics() =>
        [.. new[] { Role.Communications, Role.Multimedia, Role.Console }.Select(r => Default(DataFlow.Capture, r)).OfType<AudioDevice>()];

    /// <summary>Picks a microphone automatically. Never "Stereo Mix", which records the PC's own sound.</summary>
    public static AudioDevice? PickMic(List<AudioDevice> mics, IEnumerable<AudioDevice> defaults)
    {
        var real = mics.FindAll(d => !d.Name.Contains("Stereo Mix", StringComparison.OrdinalIgnoreCase)
                                     && !d.Name.Contains("What U Hear", StringComparison.OrdinalIgnoreCase));
        return defaults.FirstOrDefault(real.Contains) ?? real.FirstOrDefault();
    }

    public static AudioDevice? DefaultOutput() => Default(DataFlow.Render, Role.Multimedia);

    public static MMDevice Open(string id)
    {
        using var e = new MMDeviceEnumerator();
        return e.GetDevice(id);
    }

    private static AudioDevice? Default(DataFlow flow, Role role)
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            if (!e.HasDefaultAudioEndpoint(flow, role)) return null;
            using var d = e.GetDefaultAudioEndpoint(flow, role);
            return new AudioDevice(d.ID, d.FriendlyName);
        }
        catch (COMException) { return null; }
    }

    private static List<AudioDevice> List(DataFlow flow)
    {
        var result = new List<AudioDevice>();
        try
        {
            using var e = new MMDeviceEnumerator();
            foreach (var d in e.EnumerateAudioEndPoints(flow, DeviceState.Active))
                using (d)
                    try { result.Add(new AudioDevice(d.ID, d.FriendlyName)); }
                    catch (COMException) { } // unplugged while we were looking
        }
        catch (COMException) { } // Windows audio is not running
        return result;
    }
}
