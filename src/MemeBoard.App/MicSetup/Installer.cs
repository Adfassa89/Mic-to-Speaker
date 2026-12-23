using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using MemeBoard.Core;
using Microsoft.Win32;

namespace MemeBoard.App.MicSetup;

public enum MicStatus { NotSetUp, Ready, Outdated, EnhancementsOff, Occupied }

/// <summary>
/// Attaches and removes the effect. Runs as administrator. It only fills empty places and only
/// removes its own effect, so other sound software keeps its settings.
/// </summary>
public static class Installer
{
    /// <summary>Everything one of our effects leaves on a PC.</summary>
    private sealed record Identity(string Clsid, string Record, string[] Files)
    {
        public string ComKey => @"SOFTWARE\Classes\CLSID\" + Clsid;
        public string EffectKey => @"SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\" + Clsid;
        public bool Is(object? value) => value is string s && s.Equals(Clsid, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly Identity Ours = new("{8E2C7B14-3D5A-4F0E-A6B9-51C7D20F9A38}", @"SOFTWARE\MemeBoard", [Path.Combine(MemeFeed.Folder, "effect.dll"), MemeFeed.FilePath]);
    /// <summary>The test app that came before this. Setup and removal clean it up too.</summary>
    private static readonly Identity Trial = new("{5B0E6B0B-6F0B-4C52-9E61-7F6C1D2A9A11}", @"SOFTWARE\MemeBoardTrial",
        [Path.Combine(Path.GetDirectoryName(MemeFeed.Folder)!, "MemeBoard Trial", "effect.dll"), @"C:\ProgramData\MemeBoardTrial\shared.bin", @"C:\ProgramData\MemeBoardTrial\trace.txt"]);
    private static readonly Identity[] Both = [Ours, Trial];

    private static readonly string Dll = Ours.Files[0];
    private static readonly Lazy<string> OwnHash = new(() =>
    {
        using var effect = EffectFile();
        return effect is null ? "" : Convert.ToHexString(SHA256.HashData(effect));
    });
    private static readonly string[] SoundModes = ["{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}", "{98951333-B9CD-48B1-A0A3-FF40682D73F7}"]; // normal and voice chat

    private static Stream? EffectFile() => typeof(Installer).Assembly.GetManifestResourceStream("effect");

    /// <summary>Whether MemeBoard can be heard on this microphone. Only reads.</summary>
    public static MicStatus Status(string endpointId)
    {
        string guid = Microphone.GuidOf(endpointId);
        int? ourPlace = PlaceOf(guid, Ours);
        int? trialPlace = PlaceOf(guid, Trial);
        using var record = Registry.LocalMachine.OpenSubKey(Ours.Record);
        bool current = record?.GetValue("EffectHash") as string == OwnHash.Value && File.Exists(Dll) && File.Exists(MemeFeed.FilePath);
        return Decide([.. Microphones.Effects(guid).Keys.Where(n => n != trialPlace)], ourPlace, Microphones.EnhancementsAreOff(guid), current);
    }

    /// <param name="used">Every occupied place, ours included.</param>
    public static MicStatus Decide(int[] used, int? ourPlace, bool enhancementsOff, bool current) =>
        ourPlace is null && SlotPlan.Order(used).Length == 0 ? MicStatus.Occupied
        : enhancementsOff ? MicStatus.EnhancementsOff
        : ourPlace is null ? MicStatus.NotSetUp
        : current ? MicStatus.Ready
        : MicStatus.Outdated;

    /// <summary>The microphone that has our effect, or null.</summary>
    public static string? AttachedGuid() => Array.Find(AllGuids(), g => PlaceOf(g, Ours) is not null);

    /// <summary>True if Remove still has something to do.</summary>
    public static bool AnythingLeft() => Both.Any(who =>
    {
        using var com = Registry.LocalMachine.OpenSubKey(who.ComKey);
        return com is not null || who.Files.Any(File.Exists) || AllGuids().Any(g => PlaceOf(g, who) is not null);
    });

    private static int? PlaceOf(string guid, Identity who)
    {
        using var fx = Registry.LocalMachine.OpenSubKey(Microphones.FxPath(guid));
        foreach (int slot in SlotPlan.All)
            if (who.Is(fx?.GetValue(Microphones.SlotValue(slot)))) return slot;
        return null;
    }

    public static string LastReport()
    {
        using var record = Registry.LocalMachine.OpenSubKey(Ours.Record);
        return record?.GetValue("Report") as string ?? "";
    }

    /// <summary>Why the last setup was not even tried, or null.</summary>
    public static string? LastReason() =>
        Array.Find(LastReport().Split('\n', StringSplitOptions.TrimEntries), l => l.StartsWith(NotTried))?[NotTried.Length..];

    private const string NotTried = "Not tried: ";

    /// <summary>Tries the allowed places one by one until voice chat hears the beep. Returns success.</summary>
    public static bool Attach(Microphone mic, StringBuilder report)
    {
        void Say(string line) => report.AppendLine(line);
        // Everything that can fail is checked before anything is changed.
        Say($"Microphone: {mic.Name}");
        if (Microphones.EnhancementsAreOff(mic.Guid))
        {
            Say(NotTried + "\"Audio enhancements\" are off for this microphone. Turn them on in Windows' sound settings, then try again.");
            return false;
        }
        // An older MemeBoard or the trial does not count as other software.
        int?[] own = [.. Both.Select(who => PlaceOf(mic.Guid, who))];
        int[] order = SlotPlan.Order([.. Microphones.Effects(mic.Guid).Keys.Where(n => !own.Contains(n))]);
        if (order.Length == 0)
        {
            Say(NotTried + "Other sound software already uses this microphone. Choose another one, or use VB-Cable instead.");
            return false;
        }
        var before = Listener.Listen(mic.EndpointId, voiceChat: true, () => { });
        var beforeNormal = Listener.Listen(mic.EndpointId, voiceChat: false, () => { });
        Say($"Before: voice-chat app: {(before.Works ? "microphone works" : before.Problem)}, normal app: {(beforeNormal.Works ? "microphone works" : beforeNormal.Problem)}");
        if (!before.Works)
        {
            Say(NotTried + $"I couldn't record this microphone: {before.Problem}. Check that it is connected and that Windows lets desktop apps use it, then try again.");
            return false;
        }

        if (own.Any(n => n is not null) || AnythingLeft()) Remove(report);
        bool success = false;
        try
        {
            CopyFiles();
            foreach (int slot in order)
            {
                WithSoundStopped(() => { Detach(); Fill(mic.Guid, slot); }, evenIfRunning: false);
                using var feed = new MemeFeed();
                feed.Mixer.MemeVolume = 1;
                void Beep() => feed.Mixer.Play("beep", Stereo(Tone.Beep()));
                var chat = Listener.Listen(mic.EndpointId, voiceChat: true, Beep);
                Say($"Place {slot}, voice-chat app: {chat}");
                if (!chat.Beep) continue;
                var normal = Listener.Listen(mic.EndpointId, voiceChat: false, Beep);
                Say($"Place {slot}, normal app: {normal}");
                if (!normal.Works && beforeNormal.Works) continue; // never break other programs' recording
                using (var record = Registry.LocalMachine.CreateSubKey(Ours.Record)) record.SetValue("EffectHash", OwnHash.Value); // proven, so Status may say Ready
                return success = true;
            }
            Say("No place worked.");
            return false;
        }
        finally
        {
            if (!success)
            {
                Say("Undoing every change.");
                Remove(report);
                var after = Listener.Listen(mic.EndpointId, voiceChat: true, () => { });
                Say($"After undoing: {(after.Works ? "microphone works" : after.Problem)}");
            }
        }
    }

    /// <summary>Returns false if something could not be deleted yet.</summary>
    public static bool Remove(StringBuilder report)
    {
        WithSoundStopped(Detach, evenIfRunning: true);
        bool gone = true;
        foreach (var who in Both)
        {
            Registry.LocalMachine.DeleteSubKeyTree(who.ComKey, throwOnMissingSubKey: false);
            Registry.LocalMachine.DeleteSubKeyTree(who.EffectKey, throwOnMissingSubKey: false);
            Registry.LocalMachine.DeleteSubKeyTree(who.Record, throwOnMissingSubKey: false);
            foreach (string file in who.Files) gone &= DeleteFile(file);
        }
        report.AppendLine(gone ? "Removed. Your microphone settings are as they were."
            : "Removed from the microphone. One unused file could not be deleted yet; restart your PC and click Remove again.");
        return gone;
    }

    public static void SaveReport(string report)
    {
        using var record = Registry.LocalMachine.CreateSubKey(Ours.Record);
        record.SetValue("Report", report);
    }

    public static float[] Stereo(float[] mono) => [.. mono.SelectMany(x => new[] { x, x })];

    // ---- The microphone's settings ----

    private static string[] AllGuids()
    {
        using var root = Registry.LocalMachine.OpenSubKey(Microphones.Root);
        return root?.GetSubKeyNames() ?? [];
    }

    private static void Fill(string guid, int slot)
    {
        using var fx = OpenForChange(guid) ?? throw new InvalidOperationException("Windows keeps no effect settings for this microphone.");
        if (fx.GetValue(Microphones.SlotValue(slot)) is not null) throw new InvalidOperationException($"Place {slot} is no longer empty.");
        bool addModes = slot >= 5 && fx.GetValue(Microphones.ModesValue(slot)) is null;
        using (var record = Registry.LocalMachine.CreateSubKey(Ours.Record)) record.SetValue("AddedModes", addModes ? $"{guid}|{slot}" : "");
        if (addModes) fx.SetValue(Microphones.ModesValue(slot), SoundModes, RegistryValueKind.MultiString);
        fx.SetValue(Microphones.SlotValue(slot), Ours.Clsid, RegistryValueKind.String);
    }

    /// <summary>Takes our effects off every microphone, and nothing else.</summary>
    private static void Detach()
    {
        foreach (var who in Both)
        {
            using var record = Registry.LocalMachine.OpenSubKey(who.Record, writable: true);
            string[] added = (record?.GetValue("AddedModes") as string ?? "").Split('|');
            foreach (string guid in AllGuids())
                foreach (int slot in SlotPlan.All)
                {
                    using var look = Registry.LocalMachine.OpenSubKey(Microphones.FxPath(guid));
                    bool ours = who.Is(look?.GetValue(Microphones.SlotValue(slot)));
                    bool oursModes = added is [var g, var n] && g == guid && n == slot.ToString();
                    if (!ours && !oursModes) continue;
                    using var fx = OpenForChange(guid);
                    if (ours) fx?.DeleteValue(Microphones.SlotValue(slot), throwOnMissingValue: false);
                    if (oursModes) fx?.DeleteValue(Microphones.ModesValue(slot), throwOnMissingValue: false);
                }
            // Forget it, so a later removal cannot take away a setting that another program adds here.
            record?.SetValue("AddedModes", "");
        }
    }

    /// <summary>Administrators may set values here but not create keys, so this asks for exactly that.</summary>
    private static RegistryKey? OpenForChange(string guid) => Registry.LocalMachine.OpenSubKey(
        Microphones.FxPath(guid), RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.QueryValues | RegistryRights.SetValue);

    // ---- Files ----

    private static void CopyFiles()
    {
        using var effect = EffectFile()
            ?? throw new InvalidOperationException("This copy of the app was built without the effect.");
        using (var record = Registry.LocalMachine.CreateSubKey(Ours.Record)) record.DeleteValue("EffectHash", throwOnMissingValue: false);
        Directory.CreateDirectory(MemeFeed.Folder);
        using (var file = File.Create(Dll)) effect.CopyTo(file);
        MakeSharedFile();

        using (var com = Registry.LocalMachine.CreateSubKey(Ours.ComKey + @"\InprocServer32"))
        {
            com.SetValue(null, Dll);
            com.SetValue("ThreadingModel", "Both");
        }
        using var key = Registry.LocalMachine.CreateSubKey(Ours.EffectKey);
        key.SetValue("FriendlyName", "MemeBoard");
        key.SetValue("Copyright", "MemeBoard");
        foreach (var (name, value) in new[] { ("MajorVersion", 1), ("MinorVersion", 0), ("Flags", 15), ("MinInputConnections", 1), ("MaxInputConnections", 1),
                                              ("MinOutputConnections", 1), ("MaxOutputConnections", 1), ("MaxInstances", -1), ("NumAPOInterfaces", 1) })
            key.SetValue(name, value, RegistryValueKind.DWord);
        key.SetValue("APOInterface0", "{FD7F2B29-24D0-4b5c-B177-592C39F9CA10}");
    }

    /// <summary>Everyone may write sounds into this one file; the folder stays closed to them.</summary>
    private static void MakeSharedFile()
    {
        File.Delete(MemeFeed.FilePath);
        File.WriteAllBytes(MemeFeed.FilePath, new byte[MemeFeed.FileSize]);
        var file = new FileInfo(MemeFeed.FilePath);
        var fileRules = file.GetAccessControl();
        fileRules.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Read | FileSystemRights.Write, AccessControlType.Allow));
        file.SetAccessControl(fileRules);
    }

    /// <summary>
    /// Deletes one of our own files, and its folder only if nothing else is in it. Windows lets go
    /// of the effect a moment after its sound service stops.
    /// </summary>
    public static bool DeleteFile(string path)
    {
        for (int i = 0; i < 10 && File.Exists(path); i++)
            try { File.Delete(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        string folder = Path.GetDirectoryName(path)!;
        try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // an empty folder is harmless
        return !File.Exists(path);
    }

    // ---- Windows' sound services ----

    /// <summary>Windows reads effect settings when its sound services start, so they restart around a change.</summary>
    /// <param name="evenIfRunning">Make the change even if a service refuses to stop. Used for undoing.</param>
    private static void WithSoundStopped(Action change, bool evenIfRunning)
    {
        var stopped = new List<string>();
        Exception? problem = null;
        try
        {
            try { Stop("AudioEndpointBuilder", stopped); }
            catch (Exception e) when (evenIfRunning && e is (InvalidOperationException or System.ServiceProcess.TimeoutException)) { }
            change();
        }
        finally
        {
            foreach (string name in Enumerable.Reverse(stopped).Prepend("Audiosrv").Prepend("AudioEndpointBuilder").Distinct(StringComparer.OrdinalIgnoreCase))
                try { StartService(name); }
                catch (InvalidOperationException e)
                {
                    // Another program's helper service that will not start must not hold up Windows' own.
                    if (name is "Audiosrv" or "AudioEndpointBuilder") problem ??= e;
                }
        }
        if (problem is not null) throw problem;
        Thread.Sleep(1500);
    }

    /// <summary>Stops a service after everything that depends on it.</summary>
    private static void Stop(string name, List<string> stopped)
    {
        using var service = new ServiceController(name);
        foreach (var dependent in service.DependentServices) using (dependent) Stop(dependent.ServiceName, stopped);
        service.Refresh();
        if (service.Status == ServiceControllerStatus.Stopped) return;
        stopped.Add(service.ServiceName);
        if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
    }

    private static void StartService(string name)
    {
        using var service = new ServiceController(name);
        for (int attempt = 1; ; attempt++)
            try
            {
                service.Refresh();
                if (service.Status == ServiceControllerStatus.Running) return;
                if (service.Status == ServiceControllerStatus.Stopped) service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                return;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ServiceProcess.TimeoutException)
            {
                if (attempt == 3) throw new InvalidOperationException("Windows' sound service did not start again. Please restart your PC.", e);
                Thread.Sleep(1000);
            }
    }
}
