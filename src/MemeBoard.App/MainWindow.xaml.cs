using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MemeBoard.Core;
using Microsoft.Win32;

namespace MemeBoard.App;

public partial class MainWindow : Window
{
    private const string TalkKeyTarget = "talk-key", StopKeyTarget = "stop-key";
    private static readonly HotKey Escape = new(0x01, false);
    private static readonly AudioDevice Automatic = new("", "Automatic");

    private readonly SettingsStore _store;
    private readonly AppSettings _settings;
    private readonly string _soundsFolder;
    private readonly SoundLibrary _library;
    private readonly HotKeyRouter _router;
    private readonly SoundCache _cache;
    private readonly AudioEngine _engine = new();
    private readonly FolderScanner _scanner = new();
    private readonly TalkKey _talkKey = new();
    private readonly Dictionary<string, SoundTile> _tiles = [];
    private readonly DispatcherTimer _tick, _saveSoon;
    private readonly KeyCapture _capture = new(); // waits for a sound's key, or for one of the two targets above
    private DiscordHelpWindow? _help;
    private MicSetupWindow? _micSetup;
    private Route _route;
    private bool _renaming;
    private int _stopCount;
    private bool _loading = true;

    public MainWindow(string dataFolder)
    {
        InitializeComponent();
        _store = new SettingsStore(dataFolder);
        _soundsFolder = Path.Combine(dataFolder, "sounds");
        _settings = _store.Load();
        _library = new SoundLibrary(_settings);
        _library.MergeBuiltIns(BuiltInSounds.All);
        _router = new HotKeyRouter(_settings);
        _cache = new SoundCache(LoadSound, spare: 8);

        _router.PlayRequested += Play;
        _router.StopRequested += StopAll;
        _capture.Captured += OnCaptured;
        _engine.StateChanged += () => Dispatcher.BeginInvoke(ShowState);
        _scanner.Changed += (folder, files) => Dispatcher.BeginInvoke(() =>
        {
            if (folder == _settings.SoundsFolder) OnFolderChanged(files);
        });
        AppDomain.CurrentDomain.UnhandledException += (_, _) => _talkKey.Release();

        _saveSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveSoon.Tick += (_, _) => SaveNow();
        _tick = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
        _tick.Tick += (_, _) => OnTick();

        Volume.Value = _settings.MemeVolume;
        Hear.IsChecked = _settings.HearMemes;
        HoldTalk.IsChecked = _settings.HoldTalkKey;
        FillDevices();
        _route = AudioEngine.ChooseRoute(_settings.Route, cableInstalled: CableBox.Items.Count > 1);
        ShowRoute();
        _loading = false;

        _engine.MemeVolume = _settings.MemeVolume;
        _engine.HearMemes = _settings.HearMemes;
        StartEngine();
        SyncFolder(_settings.SoundsFolder);
        ShowOnOff();
        ShowState();
        Say("Click a sound to play it. Click its key to change the hotkey.");
        _tick.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var keys = new RawKeyListener((HwndSource)PresentationSource.FromVisual(this)!);
        keys.Down += OnKeyDownAnywhere;
        keys.Up += OnKeyUpAnywhere;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_micSetup is { } setup)
        {
            setup.Close();
            e.Cancel = _micSetup is not null; // it stays open while it changes the microphone
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _tick.Stop();
        _talkKey.Release();
        SaveNow();
        _scanner.Dispose();
        _engine.Dispose();
        base.OnClosed(e);
    }

    // ---- Playing ----

    private float[] LoadSound(SoundEntry s) => s.Source switch
    {
        SoundSource.BuiltIn => SoundLoader.LoadBuiltIn(s.Id),
        SoundSource.Added => SoundLoader.Load(Path.Combine(_soundsFolder, s.FileName)),
        _ => SoundLoader.Load(s.FileName),
    };

    private SoundEntry? Find(string id) => _settings.Sounds.Find(s => s.Id == id);

    private async void Play(string id)
    {
        if (Find(id) is not { } sound) return;
        int stops = _stopCount;
        if (await LoadOrExplain(sound) is not { } samples || stops != _stopCount) return;
        if (_settings.HoldTalkKey) _talkKey.Update(true, _settings.TalkKey);
        _engine.Play(id, samples);
    }

    private async Task<float[]?> LoadOrExplain(SoundEntry sound)
    {
        var tile = Tile(sound.Id);
        try
        {
            var samples = await _cache.Get(sound);
            tile.Error = "";
            return samples;
        }
        catch (Exception e)
        {
            tile.Error = e is SoundLoadException ? e.Message : "I couldn't open this file. Try again in a moment.";
            return null;
        }
    }

    private void StopAll()
    {
        _stopCount++; // also cancels sounds that are still loading
        _engine.StopAll();
        _talkKey.Release();
    }

    private void PreloadKeyedSounds()
    {
        foreach (var s in _settings.Sounds.Where(s => s.Key is not null && !s.Missing).ToList()) _ = LoadOrExplain(s);
    }

    private void OnTick()
    {
        VoiceBar.Value = Math.Max(_engine.TakeVoiceLevel(), VoiceBar.Value * 0.8);
        _talkKey.Update(_settings.HoldTalkKey && _engine.IsPlaying, _settings.TalkKey);
    }

    // ---- Keys ----

    private void OnKeyDownAnywhere(HotKey key)
    {
        bool typing = _renaming || (IsActive && Keyboard.FocusedElement is TextBox);
        _router.Enabled = OnOff.IsChecked == true && !_capture.SwallowsKeys && !typing;
        _talkKey.UserDown(key);
        _router.KeyDown(key);
        _capture.KeyDown(key);
    }

    private void OnKeyUpAnywhere(HotKey key)
    {
        _talkKey.UserUp(key);
        _router.KeyUp(key);
        _capture.KeyUp(key);
    }

    private void BeginCapture(string target)
    {
        if (_capture.Target == target) _capture.Cancel();
        else _capture.Begin(target);
        Say(_capture.Target is null ? "" : "Press the key you want. Esc cancels.");
        ShowSounds();
    }

    /// <summary>Leaving the window while choosing a key must not leave the hotkeys switched off.</summary>
    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (_capture.Target is null) return;
        _capture.Cancel();
        Say("No key was chosen.");
        ShowSounds();
    }

    private void OnCaptured(string target, HotKey key)
    {
        if (key == Escape) Say("Cancelled.");
        else
            try
            {
                if (target == TalkKeyTarget) _library.SetTalkKey(key);
                else if (target == StopKeyTarget) _library.SetStopKey(key);
                else _library.Assign(target, key);
                Say($"{KeyNames.Of(key)} is set.");
                if (Find(target) is { } sound) _ = LoadOrExplain(sound);
                Save();
            }
            catch (InvalidOperationException e) { Say(e.Message); }
        ShowSounds();
    }

    /// <summary>Stops Space or Enter from also clicking a button while a key is being chosen.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e) => e.Handled = _capture.SwallowsKeys;

    // ---- The list ----

    private SoundTile Tile(string id)
    {
        if (!_tiles.TryGetValue(id, out var tile)) _tiles[id] = tile = new SoundTile(id);
        return tile;
    }

    private void ShowSounds()
    {
        string search = SearchBox.Text.Trim();
        var shown = new List<SoundTile>();
        foreach (var s in _settings.Sounds)
        {
            var tile = Tile(s.Id);
            tile.Show(s, _capture.Target == s.Id);
            bool wanted = !s.Missing
                && (ShowAll.IsChecked == true || ShowStarter.IsChecked == true == (s.Source == SoundSource.BuiltIn))
                && s.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase);
            if (wanted) shown.Add(tile);
        }

        // Replacing the list scrolls it to the top, so only do it when it really changed.
        var current = (Rows.ItemsSource as IEnumerable<SoundTile[]>)?.SelectMany(r => r);
        if (current is null || !current.SequenceEqual(shown)) Rows.ItemsSource = shown.Chunk(3).ToList();

        EmptyText.Text = shown.Count > 0 ? ""
            : search.Length > 0 ? $"No sound is called “{search}”."
            : "No sounds here yet. Choose a folder with your audio files, or drop a file onto this window.";
        StopKeyButton.Content = _capture.Target == StopKeyTarget ? "Press a key…" : KeyNames.Of(_settings.StopKey);
        TalkKeyButton.Content = _capture.Target == TalkKeyTarget ? "Press a key…" : _settings.TalkKey is { } k ? KeyNames.Of(k) : "Set key";
    }

    private static SoundTile TileOf(object sender) => (SoundTile)((FrameworkElement)sender).DataContext;

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        if (OnOff.IsChecked == true) Play(TileOf(sender).Id);
        else Say("Memes are off. Turn them on first.");
    }

    private void OnKeyBox(object sender, RoutedEventArgs e) => BeginCapture(TileOf(sender).Id);

    private void OnTalkKeyBox(object sender, RoutedEventArgs e) => BeginCapture(TalkKeyTarget);

    private void OnStopKeyBox(object sender, RoutedEventArgs e) => BeginCapture(StopKeyTarget);

    private void OnFilter(object sender, RoutedEventArgs e)
    {
        if (!_loading) ShowSounds();
    }

    private void OnRename(object sender, RoutedEventArgs e)
    {
        var tile = TileOf(sender);
        _renaming = true;
        string? name = RenameWindow.Ask(this, tile.Name);
        _renaming = false;
        if (name is null) return;
        _library.Rename(tile.Id, name);
        Save();
        ShowSounds();
    }

    private void OnClearKey(object sender, RoutedEventArgs e)
    {
        _library.Assign(TileOf(sender).Id, null);
        Save();
        ShowSounds();
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        string id = TileOf(sender).Id;
        if (Find(id) is not { } sound) return;
        _library.Remove(id);
        if (sound.Source == SoundSource.Added)
        {
            _cache.Forget(id);
            try { File.Delete(Path.Combine(_soundsFolder, sound.FileName)); } // our own copy, never the original
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Save();
        ShowSounds();
    }

    // ---- Adding sounds ----

    private void OnAddSound(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add sounds",
            Multiselect = true,
            Filter = "Audio files|" + string.Join(";", FolderScanner.Extensions.Select(x => "*" + x)),
        };
        if (dialog.ShowDialog(this) == true) AddFiles(dialog.FileNames);
    }

    private async void AddFiles(IReadOnlyList<string> files)
    {
        int added = 0;
        string? problem = null;
        foreach (var file in files)
        {
            Say($"Adding {Path.GetFileName(file)}…");
            try
            {
                string name = await Task.Run(() => SoundLoader.Import(file, _soundsFolder));
                _library.Add(Path.GetFileNameWithoutExtension(file), name);
                added++;
            }
            catch (SoundLoadException e) { problem = $"{Path.GetFileName(file)}: {e.Message}"; }
        }
        Say(problem ?? (added == 1 ? "Sound added. Click its key box to give it a hotkey." : $"{added} sounds added."));
        if (added > 0) Save();
        ShowSounds();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] dropped) return;
        if (dropped.FirstOrDefault(Directory.Exists) is { } folder) UseFolder(folder);
        var files = dropped.Where(File.Exists).ToList();
        if (files.Count > 0) AddFiles(files);
    }

    // ---- The user's folder ----

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the folder with your sounds" };
        if (dialog.ShowDialog(this) == true) UseFolder(dialog.FolderName);
    }

    private void UseFolder(string folder)
    {
        _settings.SoundsFolder = folder;
        SyncFolder(folder);
        Save();
    }

    private async void SyncFolder(string? folder)
    {
        FolderText.Text = folder ?? "none chosen";
        OpenFolderButton.IsEnabled = folder is not null;
        _scanner.Watch(folder);
        ShowSounds();
        IReadOnlyList<string> files = folder is null ? [] : await Task.Run(() => FolderScanner.Scan(folder));
        if (folder == _settings.SoundsFolder) OnFolderChanged(files); // else another folder was chosen meanwhile
    }

    private void OnFolderChanged(IReadOnlyList<string> files)
    {
        // A file may have been replaced by a different one with the same name.
        foreach (var s in _settings.Sounds.Where(s => s.Source == SoundSource.Folder)) _cache.Forget(s.Id);
        _library.SyncFolder(files);
        PreloadKeyedSounds();
        ShowSounds();

        if (_settings.SoundsFolder is not { } folder) return;
        if (!Directory.Exists(folder)) Say("I can't find your sounds folder. Reconnect the drive or choose another folder.");
        else if (files.Count == 0) Say("There are no audio files in your sounds folder yet.");
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_settings.SoundsFolder)) Open(_settings.SoundsFolder);
        else Say("I can't find your sounds folder. Reconnect the drive or choose another folder.");
    }

    // ---- Devices and status ----

    private void FillDevices()
    {
        bool before = _loading;
        _loading = true;
        Fill(MicBox, Devices.Mics(), _settings.MicId);
        Fill(CableBox, [.. Devices.AllOutputs().Where(d => Devices.IsVirtualCable(d.Name))], _settings.CableId);
        Fill(MonitorBox, Devices.Outputs(), _settings.MonitorId);
        _loading = before;
    }

    private static void Fill(ComboBox box, List<AudioDevice> devices, string? selectedId)
    {
        List<AudioDevice> items = [Automatic, .. devices];
        if (selectedId is not null && !devices.Exists(d => d.Id == selectedId)) items.Add(new AudioDevice(selectedId, "(not connected)"));
        box.ItemsSource = items;
        box.SelectedItem = items.Find(d => d.Id == (selectedId ?? ""));
    }

    private void OnDevicesOpened(object? sender, EventArgs e) => FillDevices();

    private void OnDeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        static string? Id(ComboBox box) => box.SelectedItem is AudioDevice { Id.Length: > 0 } d ? d.Id : null;
        _settings.MicId = Id(MicBox);
        _settings.CableId = Id(CableBox);
        _settings.MonitorId = Id(MonitorBox);
        StartEngine();
        Save();
    }

    private void StartEngine() => _engine.Start(_route, _settings.MicId, _settings.CableId, _settings.MonitorId);

    private void ShowState()
    {
        var (text, colour) = Messages.Status(_engine.State, _engine.HeadphonesMissing);
        StatusText.Text = text;
        Dot.Fill = (Brush)FindResource(colour);

        var banner = Messages.Banner(_engine.State, _engine.CableIsWindowsOutput);
        Banner.Visibility = banner is null ? Visibility.Collapsed : Visibility.Visible;
        if (banner is null) return;
        BannerText.Text = banner.Text;
        BannerButton.Content = banner.Button;
        BannerButton.Tag = banner.Target;
    }

    private void OnBannerButton(object sender, RoutedEventArgs e)
    {
        if (BannerButton.Tag is Messages.SetupTarget) ShowMicSetup();
        else Open((string)BannerButton.Tag);
    }

    /// <summary>Hides what only VB-Cable needs: its device list and the voice level.</summary>
    private void ShowRoute()
    {
        var cableOnly = _route == Route.Cable ? Visibility.Visible : Visibility.Collapsed;
        CablePanel.Visibility = VoiceBar.Visibility = cableOnly;
        CableColumn.Width = _route == Route.Cable ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        CableGap.Width = new GridLength(_route == Route.Cable ? 14 : 0);
    }

    private void ChooseRoute(Route route, string? micId)
    {
        _settings.Route = _route = route;
        _settings.MicId = micId;
        FillDevices();
        ShowRoute();
        StartEngine();
        Save();
        _help?.Close(); // its steps may no longer be right
    }

    /// <summary>The microphone in use, also when the choice is "Automatic".</summary>
    private AudioDevice? CurrentMic()
    {
        var mics = Devices.Mics();
        return _settings.MicId is { } id ? mics.Find(m => m.Id == id) : Devices.PickMic(mics, Devices.DefaultMics());
    }

    private void OnMicSetup(object sender, RoutedEventArgs e) => ShowMicSetup();

    private void ShowMicSetup()
    {
        if (_micSetup is null)
        {
            _micSetup = new MicSetupWindow(_engine, () => (_route, CurrentMic()?.Id), ChooseRoute) { Owner = this };
            _micSetup.Closed += (_, _) => _micSetup = null;
            _micSetup.Show();
        }
        _micSetup.Activate();
    }

    private void OnDiscordHelp(object sender, RoutedEventArgs e) => ShowHelp();

    /// <summary>Not a blocking dialog: its last step asks the user to play a sound.</summary>
    private void ShowHelp()
    {
        if (_help is null)
        {
            _help = new DiscordHelpWindow(_route, CurrentMic()?.Name) { Owner = this };
            _help.Closed += (_, _) => _help = null;
            _help.Show();
        }
        _help.Activate();
    }

    private void OnOnOff(object sender, RoutedEventArgs e)
    {
        if (OnOff.IsChecked != true) StopAll();
        ShowOnOff();
    }

    private void ShowOnOff() => OnOff.Content = OnOff.IsChecked == true ? "Memes ON" : "Memes OFF";

    private void OnStopAll(object sender, RoutedEventArgs e) => StopAll();

    private void OnVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.MemeVolume = _engine.MemeVolume = (float)e.NewValue;
        Save();
    }

    private void OnHear(object sender, RoutedEventArgs e)
    {
        _settings.HearMemes = _engine.HearMemes = Hear.IsChecked == true;
        Save();
    }

    private void OnHoldTalk(object sender, RoutedEventArgs e)
    {
        _settings.HoldTalkKey = HoldTalk.IsChecked == true;
        if (_settings.HoldTalkKey && _settings.TalkKey is null) BeginCapture(TalkKeyTarget);
        Save();
    }

    private void Say(string text) => Message.Text = text;

    private void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { Say($"I couldn't open {target}. Please open it yourself."); }
    }

    /// <summary>For the automatic build check: opens the two help windows.</summary>
    public void ShowForPicture()
    {
        ShowMicSetup();
        ShowHelp();
    }

    // ---- Saving ----

    private void Save()
    {
        _saveSoon.Stop();
        _saveSoon.Start();
    }

    private void SaveNow()
    {
        _saveSoon.Stop();
        try { _store.Save(_settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("I couldn't save your settings. Check that your disk isn't full."); }
    }
}
