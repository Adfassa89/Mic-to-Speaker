using System.Text;
using MemeBoard.Core;

namespace MemeBoard.App.MicSetup;

public static class MicReport
{
    /// <summary>Describes every microphone and what is attached to it, for when setup fails. Changes nothing.</summary>
    public static string Text()
    {
        var r = new StringBuilder().AppendLine($"Windows {Environment.OSVersion.Version}");
        foreach (var mic in Microphones.Connected())
        {
            var effects = Microphones.Effects(mic.Guid);
            r.AppendLine().AppendLine(mic.Name);
            foreach (var (slot, name) in effects) r.AppendLine($"  Place {slot} is used by: {name}");
            r.AppendLine($"  Status: {Installer.Status(mic.EndpointId)}, free places: {string.Join(", ", SlotPlan.Order(effects.Keys))}");
        }
        return r.ToString();
    }
}
