using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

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
            var root = (FrameworkElement)window.Content;
            var image = new RenderTargetBitmap((int)root.ActualWidth * 2, (int)root.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
            image.Render(root);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
            using (var file = File.Create(picture)) png.Save(file);
            window.Close();
            Shutdown(0);
        };
        timer.Start();
    }
}
