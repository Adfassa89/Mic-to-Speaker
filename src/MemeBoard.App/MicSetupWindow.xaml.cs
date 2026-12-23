using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using MemeBoard.App.MicSetup;
using MemeBoard.Core;

namespace MemeBoard.App;

public partial class MicSetupWindow
{
    private readonly AudioEngine _engine;
    private readonly Action<Route, string?> _choose;
    private bool _busy;

    /// <param name="micId">The microphone to show first.</param>
    /// <param name="choose">Saves the chosen way and microphone, and starts using them.</param>
    public MicSetupWindow(AudioEngine engine, string? micId, Action<Route, string?> choose)
    {
        InitializeComponent();
        _engine = engine;
        _choose = choose;
        var mics = Microphones.Connected().FindAll(m => !Devices.IsVirtualCable(m.Name));
        MicBox.ItemsSource = mics;
        MicBox.SelectedItem = mics.Find(m => m.EndpointId == micId) ?? mics.FirstOrDefault();
        ShowStatus();
    }

    private void OnMicChosen(object sender, RoutedEventArgs e) => ShowStatus();

    private void ShowStatus()
    {
        var mic = MicBox.SelectedItem as Microphone;
        var status = mic is null ? MicStatus.NotSetUp : Installer.Status(mic.EndpointId);
        if (mic is null) Say("No microphone is connected.", "Plug one in, then open this window again.");
        else
            _ = status switch
            {
                MicStatus.Ready => Say("Set up on this microphone.", $"In Discord, set Input Device to {mic.Name} and Noise Suppression to None."),
                MicStatus.Outdated => Say("Needs a repair.", "Click Repair to add MemeBoard to this microphone again."),
                MicStatus.EnhancementsOff => Say("“Audio enhancements” are off for this microphone.", "In Windows' sound settings, open this microphone and turn them on. Then open this window again."),
                MicStatus.Occupied => Say("Other sound software already uses this microphone.", "MemeBoard won't replace it. Choose another microphone, or use VB-Cable instead."),
                _ => Say("Not set up on this microphone yet.", "Windows will ask for permission once."),
            };
        SetUpButton.Content = status == MicStatus.Outdated ? "Repair" : "Set up";
        Enable(status);
    }

    private void Enable(MicStatus? status = null)
    {
        status ??= MicBox.SelectedItem is Microphone mic ? Installer.Status(mic.EndpointId) : MicStatus.NotSetUp;
        MicBox.IsEnabled = CloseButton.IsEnabled = CopyButton.IsEnabled = CableButton.IsEnabled = !_busy;
        SetUpButton.IsEnabled = !_busy && MicBox.SelectedItem is not null && status is (MicStatus.NotSetUp or MicStatus.Outdated);
        TestButton.IsEnabled = !_busy && status == MicStatus.Ready;
        RemoveButton.IsEnabled = !_busy && Installer.AttachedGuid() is not null;
    }

    private bool Say(string status, string detail)
    {
        StatusText.Text = status;
        DetailText.Text = detail;
        return true;
    }

    private async void OnSetUp(object sender, RoutedEventArgs e)
    {
        if (MicBox.SelectedItem is not Microphone mic) return;
        if (MessageBox.Show(this, "All sound on your PC will stop and start a few times, for up to two minutes. Leave any call and close your game first.\n\nReady?",
                "Set up your microphone", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        int? code = await RunAsAdministrator("Setting up your microphone…", "--mic-setup", mic.Guid);
        if (code is null) return;
        if (code == 0)
        {
            _choose(Route.InMic, mic.EndpointId);
            Say("Done. Your memes now go through this microphone.", $"In Discord, set Input Device to {mic.Name} and Noise Suppression to None.");
        }
        else Say("It didn't work on this microphone, so nothing was left on it.", "Click “Copy report” and send it to whoever helps you with MemeBoard, choose another microphone, or use VB-Cable instead.");
    }

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Sound on your PC will stop for a few seconds. Leave any call first.\n\nRemove MemeBoard from your microphone?",
                "Remove", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        int? code = await RunAsAdministrator("Putting your microphone back as it was…", "--mic-remove");
        if (code == 0) Say("Removed. Your microphone settings are as they were.", "Your sounds and hotkeys are kept. Click Set up to use memes again.");
        else if (code is not null) Say("I couldn't remove everything.", "Restart your PC, then try again.");
    }

    /// <summary>Returns the result code, or null if the user refused permission.</summary>
    private async Task<int?> RunAsAdministrator(string status, params string[] arguments)
    {
        _busy = true;
        Say(status, "Please wait. This window closes only when it's safe.");
        Enable();
        try
        {
            await _engine.Pause(); // setup restarts Windows' sound and replaces the shared file
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = true, Verb = "runas" })!;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception)
        {
            Say("Windows' permission was not given.", "Nothing was changed.");
            return null;
        }
        finally
        {
            _engine.Resume();
            _busy = false;
            Enable();
        }
    }

    private async void OnTest(object sender, RoutedEventArgs e)
    {
        if (MicBox.SelectedItem is not Microphone mic) return;
        if (_engine.MemeVolume < 0.1f)
        {
            Say("Meme volume is almost zero.", "Turn it up in the main window, then test again.");
            return;
        }
        _choose(Route.InMic, mic.EndpointId);
        _busy = true;
        Enable();
        Say("Listening…", "You should hear a beep.");
        var beep = Installer.Stereo(Tone.Beep());
        var heard = await Task.Run(() =>
        {
            SpinWait.SpinUntil(() => _engine.State == EngineState.Running, TimeSpan.FromSeconds(5));
            return Listener.Listen(mic.EndpointId, voiceChat: true, () => _engine.Play("test-beep", beep));
        });
        _busy = false;
        Enable();
        if (heard.Beep) Say("It works: the beep came through your microphone.", "If friends still don't hear memes, check that Discord uses this microphone and that Noise Suppression is None.");
        else if (heard.Works) Say("The beep didn't come through.", "Click Remove, then Set up again. Also close other programs that change your microphone's sound.");
        else Say("I couldn't record this microphone.", char.ToUpper(heard.Problem![0]) + heard.Problem[1..] + ".");
    }

    private void OnUseCable(object sender, RoutedEventArgs e)
    {
        _choose(Route.Cable, (MicBox.SelectedItem as Microphone)?.EndpointId);
        Say("Now using VB-Cable.", $"In Discord, set Input Device to {Messages.DiscordInput(Route.Cable, null)}. Keep MemeBoard open while you talk.");
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(MicReport.Text() + "\n--- Last setup ---\n" + Installer.LastReport()
                + $"\n--- MemeBoard ---\nState: {_engine.State}\nLast problem: {_engine.LastProblem}");
            DetailText.Text = "Report copied. Paste it into a message.";
        }
        catch (System.Runtime.InteropServices.COMException) { DetailText.Text = "The clipboard is busy. Try again."; }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = _busy;
        base.OnClosing(e);
    }
}
