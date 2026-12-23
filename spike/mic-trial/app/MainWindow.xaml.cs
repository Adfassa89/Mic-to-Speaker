using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace MicTrial;

public partial class MainWindow : Window
{
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        FillMics();
        ShowState();
    }

    private void FillMics()
    {
        string? chosen = (MicBox.SelectedItem as Microphone)?.Guid ?? Installer.Attached()?.Guid;
        var mics = Microphones.Connected().FindAll(m => !m.Name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase));
        MicBox.ItemsSource = mics;
        MicBox.SelectedItem = mics.Find(m => m.Guid == chosen) ?? mics.FirstOrDefault();
    }

    private void ShowState()
    {
        bool attached = Installer.Attached() is not null;
        if (!_busy)
        {
            Status.Text = attached ? "The trial is on" : "The trial is off";
            Help.Text = attached
                ? "Test it in Discord, then press Remove to put everything back."
                : "Choose the microphone you use in Discord. \"Check only\" changes nothing on your PC.";
        }
        MicBox.IsEnabled = !_busy && !attached;
        CheckButton.IsEnabled = !_busy;
        TryButton.IsEnabled = !_busy && !attached && MicBox.SelectedItem is not null;
        RemoveButton.IsEnabled = !_busy;
        PlayPanel.IsEnabled = !_busy && attached;
        PlayPanel.Opacity = PlayPanel.IsEnabled ? 1 : 0.45;
    }

    public void CheckNow()
    {
        FillMics();
        ShowState();
        ReportBox.Text = Report.Check();
    }

    private void OnCheck(object sender, RoutedEventArgs e) => CheckNow();

    private async void OnTry(object sender, RoutedEventArgs e)
    {
        if (MicBox.SelectedItem is not Microphone mic) return;
        if (MessageBox.Show(this, "All sound on your PC will stop and start a few times, for up to two minutes. Leave any call and close your game first.\n\nReady?",
                "Try it", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        int? code = await RunAsAdministrator("Trying your microphone…", "--attach", mic.Guid);
        if (code is null) return;
        ReportBox.Text = Report.Check() + "\n--- Trial ---\n" + Installer.LastReport();
        if (code != 0) MessageBox.Show(this, "It didn't work on this microphone. Press \"Copy report\" and send me the text, so I can see why.", "Try it");
    }

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        int? code = await RunAsAdministrator("Putting everything back…", "--remove");
        if (code is null) return;
        ReportBox.Text = (code == 0 ? "Removed. Your microphone settings are as they were.\n\n" : Installer.LastReport() + "\n") + Report.Check();
    }

    /// <summary>Returns the result code, or null if the user refused permission.</summary>
    private async Task<int?> RunAsAdministrator(string status, params string[] arguments)
    {
        _busy = true;
        Status.Text = status;
        Help.Text = "Please wait and keep this window open.";
        ShowState();
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = true, Verb = "runas" })!;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception)
        {
            ReportBox.Text = "Windows' permission was not given, so nothing was changed.";
            return null;
        }
        finally
        {
            _busy = false;
            FillMics();
            ShowState();
        }
    }

    private void OnBeep(object sender, RoutedEventArgs e) => Play(Tone.Beep());

    private void OnMeme(object sender, RoutedEventArgs e) => Play(SharedSound.HolyShit());

    private void Play(float[] sound)
    {
        try { SharedSound.Play(sound); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ReportBox.Text = "The sound could not be sent: " + e.Message; }
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(ReportBox.Text); }
        catch (System.Runtime.InteropServices.COMException) { MessageBox.Show(this, "The clipboard is busy. Try again.", "Copy report"); }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = _busy; // never leave a change half done
        base.OnClosing(e);
    }
}
