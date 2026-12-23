using MemeBoard.Core;
using Microsoft.Win32;

namespace MemeBoard.App.MicSetup;

/// <param name="Guid">Windows' name for the device, such as {1234...}.</param>
public sealed record Microphone(string Guid, string Name)
{
    private const string Prefix = "{0.0.1.00000000}.";
    public string EndpointId => Prefix + Guid;

    public static string GuidOf(string endpointId) => endpointId.StartsWith(Prefix) ? endpointId[Prefix.Length..] : endpointId;
}

/// <summary>Reads what Windows knows about microphones and their effects. Changes nothing.</summary>
public static class Microphones
{
    public const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture";
    private const string Fx = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},";
    private const string Modes = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},";
    private const string EnhancementsOff = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";

    public static string SlotValue(int slot) => Fx + slot;
    public static string ModesValue(int slot) => Modes + slot;
    public static string FxPath(string guid) => $@"{Root}\{guid}\FxProperties";

    public static List<Microphone> Connected()
    {
        var found = new List<Microphone>();
        using var root = Registry.LocalMachine.OpenSubKey(Root);
        foreach (string guid in root?.GetSubKeyNames() ?? [])
        {
            using var device = root!.OpenSubKey(guid);
            using var p = device?.OpenSubKey("Properties");
            if (p is null || device!.GetValue("DeviceState") is not int state || (state & 0xF) != 1) continue;
            found.Add(new Microphone(guid, $"{p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2")} ({p.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6")})"));
        }
        return found;
    }

    /// <summary>The occupied places and what is in each.</summary>
    public static SortedDictionary<int, string> Effects(string guid)
    {
        var used = new SortedDictionary<int, string>();
        using var fx = Registry.LocalMachine.OpenSubKey(FxPath(guid));
        foreach (int slot in SlotPlan.All)
            if (fx?.GetValue(SlotValue(slot)) is { } value)
                used[slot] = string.Join(", ", (value as string[] ?? [value.ToString() ?? ""]).Select(NameOf));
        return used;
    }

    public static bool EnhancementsAreOff(string guid)
    {
        foreach (string sub in new[] { "FxProperties", "Properties" })
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"{Root}\{guid}\{sub}");
            if (key?.GetValue(EnhancementsOff) is int and not 0) return true;
        }
        return false;
    }

    private static string NameOf(string clsid)
    {
        using var effect = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\{clsid}");
        using var plain = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Classes\CLSID\{clsid}");
        return $"{effect?.GetValue("FriendlyName") ?? plain?.GetValue(null) ?? "unknown"} {clsid}";
    }
}
