using System.Text;

namespace MicTrial;

public static class Report
{
    /// <summary>Describes every microphone and what is attached to it. Changes nothing.</summary>
    public static string Check()
    {
        var r = new StringBuilder().AppendLine($"Windows {Environment.OSVersion.Version}");
        var mics = Microphones.Connected();
        if (mics.Count == 0) r.AppendLine("No microphone is connected.");
        foreach (var mic in mics)
        {
            var effects = Microphones.Effects(mic.Guid);
            int[] order = SlotPlan.Order(effects.Keys);
            bool off = Microphones.EnhancementsAreOff(mic.Guid);
            r.AppendLine().AppendLine(mic.Name);
            foreach (var (slot, name) in effects) r.AppendLine($"  Place {slot} is used by: {name}");
            if (effects.Count == 0) r.AppendLine("  No other sound software uses it.");
            if (off) r.AppendLine("  Audio enhancements are OFF. Turn them on in Windows sound settings first.");
            if (Installer.Attached()?.Guid == mic.Guid) r.AppendLine("  Result: the trial is on for this microphone.");
            else r.AppendLine(off || order.Length == 0 ? "  Result: can't be tried as it is." : $"  Result: can be tried (places {string.Join(", ", order)}).");
        }
        return r.ToString();
    }
}
