using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MicTrial;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        switch (e.Args)
        {
            case ["--attach", var guid]: Work(r => FindMic(guid) is { } mic && Installer.Attach(mic, r)); break;
            case ["--remove"]: Work(r => { Installer.Remove(r); return true; }, forget: true); break;
            case ["--check"]: Work(r => { r.Append(Report.Check()); return true; }, save: false); break;
            case ["--smoke", var picture]: Smoke(picture); break;
            default: (MainWindow = new MainWindow()).Show(); break;
        }
    }

    private static Microphone? FindMic(string guid) =>
        Regex.IsMatch(guid, @"^\{[0-9a-fA-F-]{36}\}$") ? Microphones.Connected().Find(m => m.Guid.Equals(guid, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>Runs without a window: the part that needs administrator permission, and the automatic checks.</summary>
    private void Work(Func<StringBuilder, bool> job, bool save = true, bool forget = false)
    {
        Task.Run(() =>
        {
            var report = new StringBuilder();
            bool ok = false;
            try { ok = job(report); }
            catch (Exception x) { report.AppendLine($"Problem: {x.Message}"); }
            try
            {
                if (forget && ok) Installer.ForgetRecord();
                else if (save) Installer.SaveReport(report.ToString());
            }
            catch (Exception x) when (x is UnauthorizedAccessException or System.Security.SecurityException) { ok = false; }
            Console.Out.Write(report);
            Console.Out.Flush();
            Environment.Exit(ok ? 0 : 1);
        });
    }

    /// <summary>For the automatic build check: saves a picture of the window and exits.</summary>
    private async void Smoke(string picture)
    {
        var window = new MainWindow();
        window.Show();
        window.CheckNow();
        await Task.Delay(2500);
        var root = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        var jpeg = new JpegBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using (var file = File.Create(picture)) jpeg.Save(file);
        Shutdown(0);
    }
}
