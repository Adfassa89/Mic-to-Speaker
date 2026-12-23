using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace MicTrial;

/// <summary>
/// Attaches and removes the effect. Runs as administrator. It only fills empty places and only
/// removes its own effect, so other sound software keeps its settings.
/// </summary>
public static class Installer
{
    private const string Effect = "{5B0E6B0B-6F0B-4C52-9E61-7F6C1D2A9A11}";
    private const string Record = @"SOFTWARE\MemeBoardTrial";
    private const string ComKey = @"SOFTWARE\Classes\CLSID\" + Effect;
    private const string EffectKey = @"SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\" + Effect;
    private static readonly string ProgramFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MemeBoard Trial");
    private static readonly string Dll = Path.Combine(ProgramFolder, "effect.dll");
    private static readonly string[] SoundModes = ["{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}", "{98951333-B9CD-48B1-A0A3-FF40682D73F7}"]; // normal and voice chat

    /// <summary>The microphone and place in use, or null.</summary>
    public static (string Guid, int Slot)? Attached()
    {
        foreach (var mic in AllGuids())
            foreach (int slot in SlotPlan.All)
            {
                using var fx = Registry.LocalMachine.OpenSubKey(Microphones.FxPath(mic));
                if (IsOurs(fx?.GetValue(Microphones.SlotValue(slot)))) return (mic, slot);
            }
        return null;
    }

    public static string LastReport()
    {
        using var record = Registry.LocalMachine.OpenSubKey(Record);
        return record?.GetValue("Report") as string ?? "";
    }

    /// <summary>Tries the allowed places one by one until voice chat hears the beep. Returns success.</summary>
    public static bool Attach(Microphone mic, StringBuilder report)
    {
        void Say(string line) => report.AppendLine(line);
        if (Attached() is not null) Remove(report);

        Say($"Microphone: {mic.Name}");
        if (Microphones.EnhancementsAreOff(mic.Guid))
        {
            Say("Not tried: \"Audio enhancements\" are off for this microphone. Nothing was changed.");
            return false;
        }
        int[] order = SlotPlan.Order(Microphones.Effects(mic.Guid).Keys);
        if (order.Length == 0)
        {
            Say("Not tried: other sound software already uses this microphone. Nothing was changed.");
            return false;
        }
        var before = Listener.Listen(mic.EndpointId, voiceChat: true, () => { });
        Say($"Before: {(before.Works ? "microphone works" : before.Problem)}");
        if (!before.Works)
        {
            Say("Not tried, because the microphone could not be recorded. Nothing was changed.");
            return false;
        }

        bool success = false;
        try
        {
            CopyFiles();
            foreach (int slot in order)
            {
                WithSoundStopped(() => { Detach(); Fill(mic.Guid, slot); });
                var chat = Listener.Listen(mic.EndpointId, voiceChat: true, () => SharedSound.Play(Tone.Beep()));
                Say($"Place {slot}, voice-chat app: {chat}");
                if (!chat.Beep) continue;
                Say($"Place {slot}, normal app: {Listener.Listen(mic.EndpointId, voiceChat: false, () => SharedSound.Play(Tone.Beep()))}");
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
                AddTrace(report);
                Remove(report);
                var after = Listener.Listen(mic.EndpointId, voiceChat: true, () => { });
                Say($"After undoing: {(after.Works ? "microphone works" : after.Problem)}");
            }
        }
    }

    public static void Remove(StringBuilder report)
    {
        WithSoundStopped(Detach);
        Registry.LocalMachine.DeleteSubKeyTree(ComKey, throwOnMissingSubKey: false);
        Registry.LocalMachine.DeleteSubKeyTree(EffectKey, throwOnMissingSubKey: false);
        bool gone = DeleteFolder(ProgramFolder) & DeleteFolder(SharedSound.Folder);
        report.AppendLine(gone ? "Removed. Your microphone settings are as they were."
            : "Removed from the microphone. One unused file could not be deleted yet; press Remove again after a restart.");
    }

    public static void SaveReport(string report)
    {
        using var record = Registry.LocalMachine.CreateSubKey(Record);
        record.SetValue("Report", report);
    }

    public static void ForgetRecord() => Registry.LocalMachine.DeleteSubKeyTree(Record, throwOnMissingSubKey: false);

    /// <summary>What the effect itself wrote down, which shows whether Windows loaded it.</summary>
    public static void AddTrace(StringBuilder report)
    {
        string trace = Path.Combine(SharedSound.Folder, "trace.txt");
        try { report.AppendLine("Effect's own notes: " + (File.Exists(trace) ? string.Join("; ", File.ReadLines(trace).TakeLast(6)) : "none, so Windows never loaded it")); }
        catch (IOException) { }
    }

    // ---- The microphone's settings ----

    private static bool IsOurs(object? value) => value is string s && s.Equals(Effect, StringComparison.OrdinalIgnoreCase);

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
        using (var record = Registry.LocalMachine.CreateSubKey(Record)) record.SetValue("AddedModes", addModes ? $"{guid}|{slot}" : "");
        if (addModes) fx.SetValue(Microphones.ModesValue(slot), SoundModes, RegistryValueKind.MultiString);
        fx.SetValue(Microphones.SlotValue(slot), Effect, RegistryValueKind.String);
    }

    /// <summary>Takes our effect off every microphone, and nothing else.</summary>
    private static void Detach()
    {
        using var record = Registry.LocalMachine.OpenSubKey(Record);
        string[] added = (record?.GetValue("AddedModes") as string ?? "").Split('|');
        foreach (string guid in AllGuids())
            foreach (int slot in SlotPlan.All)
            {
                using var look = Registry.LocalMachine.OpenSubKey(Microphones.FxPath(guid));
                bool ours = IsOurs(look?.GetValue(Microphones.SlotValue(slot)));
                bool oursModes = added is [var g, var n] && g == guid && n == slot.ToString();
                if (!ours && !oursModes) continue;
                using var fx = OpenForChange(guid);
                if (ours) fx?.DeleteValue(Microphones.SlotValue(slot), throwOnMissingValue: false);
                if (oursModes) fx?.DeleteValue(Microphones.ModesValue(slot), throwOnMissingValue: false);
            }
        // Forget it, so a later Remove cannot take away a setting that another program adds here.
        if (added.Length == 2) { using var change = Registry.LocalMachine.CreateSubKey(Record); change.SetValue("AddedModes", ""); }
    }

    /// <summary>Administrators may set values here but not create keys, so this asks for exactly that.</summary>
    private static RegistryKey? OpenForChange(string guid) => Registry.LocalMachine.OpenSubKey(
        Microphones.FxPath(guid), RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.QueryValues | RegistryRights.SetValue);

    // ---- Files ----

    private static void CopyFiles()
    {
        using var effect = typeof(Installer).Assembly.GetManifestResourceStream("effect")
            ?? throw new InvalidOperationException("This copy of the app was built without the effect.");
        Directory.CreateDirectory(ProgramFolder);
        using (var file = File.Create(Dll)) effect.CopyTo(file);
        MakeSharedFolder();

        using (var com = Registry.LocalMachine.CreateSubKey(ComKey + @"\InprocServer32"))
        {
            com.SetValue(null, Dll);
            com.SetValue("ThreadingModel", "Both");
        }
        using var key = Registry.LocalMachine.CreateSubKey(EffectKey);
        key.SetValue("FriendlyName", "MemeBoard microphone trial");
        key.SetValue("Copyright", "MemeBoard");
        foreach (var (name, value) in new[] { ("MajorVersion", 1), ("MinorVersion", 0), ("Flags", 15), ("MinInputConnections", 1), ("MaxInputConnections", 1),
                                              ("MinOutputConnections", 1), ("MaxOutputConnections", 1), ("MaxInstances", -1), ("NumAPOInterfaces", 1) })
            key.SetValue(name, value, RegistryValueKind.DWord);
        key.SetValue("APOInterface0", "{FD7F2B29-24D0-4b5c-B177-592C39F9CA10}");
    }

    /// <summary>Everyone may play sounds through the shared file; only Windows' sound service may add notes.</summary>
    private static void MakeSharedFolder()
    {
        var folder = new DirectoryInfo(SharedSound.Folder);
        if (folder.Exists && folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException($"{folder.FullName} is a link, which is not safe to use.");
        folder.Create();

        static SecurityIdentifier Who(WellKnownSidType t) => new(t, null);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var rules = new DirectorySecurity();
        rules.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var (who, rights) in new[]
                 {
                     (WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl), (WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl),
                     (WellKnownSidType.LocalServiceSid, FileSystemRights.Modify), (WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute),
                 })
            rules.AddAccessRule(new FileSystemAccessRule(Who(who), rights, inherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(rules);

        File.Delete(SharedSound.FilePath);
        File.WriteAllBytes(SharedSound.FilePath, new byte[SharedSound.FileSize]);
        var file = new FileInfo(SharedSound.FilePath);
        var fileRules = file.GetAccessControl();
        fileRules.AddAccessRule(new FileSystemAccessRule(Who(WellKnownSidType.BuiltinUsersSid), FileSystemRights.Read | FileSystemRights.Write, AccessControlType.Allow));
        file.SetAccessControl(fileRules);
    }

    /// <summary>Windows lets go of the effect file a moment after its sound service stops.</summary>
    private static bool DeleteFolder(string path)
    {
        for (int i = 0; i < 10 && Directory.Exists(path); i++)
            try { Directory.Delete(path, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        return !Directory.Exists(path);
    }

    // ---- Windows' sound services ----

    /// <summary>Windows reads effect settings when its sound services start, so they restart around a change.</summary>
    private static void WithSoundStopped(Action change)
    {
        var stopped = new List<string>();
        try
        {
            Stop("AudioEndpointBuilder", stopped);
            change();
        }
        finally
        {
            foreach (string name in Enumerable.Reverse(stopped).Prepend("Audiosrv").Prepend("AudioEndpointBuilder").Distinct(StringComparer.OrdinalIgnoreCase)) StartService(name);
        }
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
