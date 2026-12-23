using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MemeBoard.App.MicSetup;

namespace MemeBoard.App;

public partial class App : Application
{
    private const string InstanceName = "MemeBoard-only-one-copy";
    private Mutex? _single;
    private EventWaitHandle? _showRequest;
    private string _dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MemeBoard");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--smoke", var picture, ..])
        {
            Smoke(picture, e.Args.ElementAtOrDefault(2));
            return;
        }

        // The part that needs administrator permission. MemeBoard itself is already open, so this comes first.
        if (e.Args is ["--mic-setup", var guid])
        {
            Work(r => Microphones.Connected().Find(m => m.Guid.Equals(guid, StringComparison.OrdinalIgnoreCase)) is { } mic && Installer.Attach(mic, r), save: true);
            return;
        }
        if (e.Args is ["--mic-remove"])
        {
            Work(r => { Installer.Remove(r); return true; }, save: false);
            return;
        }
        if (e.Args is ["--mic-check"])
        {
            Work(r => { r.Append(MicReport.Text()); return true; }, save: false);
            return;
        }

        _single = new Mutex(true, InstanceName, out bool first);
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + "-show");
        if (!first)
        {
            _showRequest.Set(); // bring the copy that is already open to the front
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUnexpected;
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal; } // a busy game must not cause crackling
        catch (System.ComponentModel.Win32Exception) { }

        var window = new MainWindow(_dataFolder);
        MainWindow = window;
        window.Show();
        ThreadPool.RegisterWaitForSingleObject(_showRequest, (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Runs without a window and ends with code 0 if it worked.</summary>
    private static void Work(Func<StringBuilder, bool> job, bool save) => Task.Run(() =>
    {
        var report = new StringBuilder();
        bool ok = false;
        try { ok = job(report); }
        catch (Exception x) { report.AppendLine($"Problem: {x.Message}"); }
        try { if (save || !ok) Installer.SaveReport(report.ToString()); }
        catch (Exception x) when (x is UnauthorizedAccessException or System.Security.SecurityException) { ok = false; }
        Console.Out.Write(report);
        Console.Out.Flush();
        Environment.Exit(ok ? 0 : 1);
    });

    private void OnUnexpected(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        string log = Path.Combine(_dataFolder, "error.log");
        try
        {
            Directory.CreateDirectory(_dataFolder);
            File.AppendAllText(log, $"{DateTime.Now:u} {e.Exception}\n\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        MessageBox.Show($"Something went wrong, but MemeBoard is still running.\n\nDetails are saved in {log}", "MemeBoard");
        if (MainWindow is not { IsLoaded: true }) Shutdown(1);
    }

    /// <summary>For the automatic build check: opens the window, saves a picture of it and exits.</summary>
    private void Smoke(string picture, string? soundsFolder)
    {
        _dataFolder = Directory.CreateTempSubdirectory("memeboard-smoke-").FullName;
        if (soundsFolder is not null)
            new Core.SettingsStore(_dataFolder).Save(new Core.AppSettings { SoundsFolder = Path.GetFullPath(soundsFolder) });
        var window = new MainWindow(_dataFolder);
        MainWindow = window;
        window.Show();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            window.ShowForPicture();
            Save(window, picture);
            foreach (Window other in window.OwnedWindows) Save(other, Path.ChangeExtension(picture, null) + "-" + other.GetType().Name + ".png");
            window.Close();
            Shutdown(0);
        };
        timer.Start();

        static void Save(Window w, string file)
        {
            w.UpdateLayout();
            var root = (FrameworkElement)w.Content;
            var image = new RenderTargetBitmap((int)root.ActualWidth * 2, (int)root.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
            image.Render(root);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
            using var stream = File.Create(file);
            png.Save(stream);
        }
    }
}
