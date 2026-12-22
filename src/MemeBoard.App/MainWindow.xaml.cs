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
    private const string CableUrl = "https://vb-audio.com/Cable/";
    private const string TalkKeyTarget = "talk-key";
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
    private string? _capturing; // the sound waiting for a key, or TalkKeyTarget
    private bool _swallowKey; // the key just chosen is still held down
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
        _engine.StateChanged += () => Dispatcher.BeginInvoke(ShowState);
        _scanner.Changed += files => Dispatcher.BeginInvoke(() => OnFolderChanged(files));

        _saveSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveSoon.Tick += (_, _) => SaveNow();
        _tick = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
        _tick.Tick += (_, _) => OnTick();

        Volume.Value = _settings.MemeVolume;
        Hear.IsChecked = _settings.HearMemes;
        HoldTalk.IsChecked = _settings.HoldTalkKey;
        StopButton.Content = $"STOP ALL  [{KeyNames.Of(_settings.StopKey)}]";
        FillDevices();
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
        keys.Up += key =>
        {
            _router.KeyUp(key);
            _swallowKey = false;
        };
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
        bool typing = IsActive && Keyboard.FocusedElement is TextBox;
        _router.Enabled = OnOff.IsChecked == true && _capturing is null && !typing && OwnedWindows.Count == 0;
        _router.KeyDown(key);
        if (_capturing is not null && IsActive) FinishCapture(key);
    }

    private void BeginCapture(string target)
    {
        _capturing = _capturing == target ? null : target;
        Say(_capturing is null ? "" : "Press the key you want. Esc cancels.");
        ShowSounds();
    }

    private void FinishCapture(HotKey key)
    {
        string target = _capturing!;
        _capturing = null;
        _swallowKey = true;
        if (key == Escape) Say("Cancelled.");
        else
            try
            {
                if (target == TalkKeyTarget) _library.SetTalkKey(key);
                else _library.Assign(target, key);
                Say($"{KeyNames.Of(key)} is set.");
                if (Find(target) is { } sound) _ = LoadOrExplain(sound);
                Save();
            }
            catch (InvalidOperationException e) { Say(e.Message); }
        ShowSounds();
    }

    /// <summary>Stops Space or Enter from also clicking a button while a key is being chosen.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e) => e.Handled = _capturing is not null || _swallowKey;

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
            tile.Show(s, _capturing == s.Id);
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
        TalkKeyButton.Content = _capturing == TalkKeyTarget ? "Press a key…" : _settings.TalkKey is { } k ? KeyNames.Of(k) : "Set key";
    }

    private static SoundTile TileOf(object sender) => (SoundTile)((FrameworkElement)sender).DataContext;

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        if (OnOff.IsChecked == true) Play(TileOf(sender).Id);
        else Say("Memes are off. Turn them on first.");
    }

    private void OnKeyBox(object sender, RoutedEventArgs e) => BeginCapture(TileOf(sender).Id);

    private void OnTalkKeyBox(object sender, RoutedEventArgs e) => BeginCapture(TalkKeyTarget);

    private void OnFilter(object sender, RoutedEventArgs e)
    {
        if (!_loading) ShowSounds();
    }

    private void OnRename(object sender, RoutedEventArgs e)
    {
        var tile = TileOf(sender);
        if (RenameWindow.Ask(this, tile.Name) is not { } name) return;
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

    private void StartEngine() => _engine.Start(_settings.MicId, _settings.CableId, _settings.MonitorId);

    private void ShowState()
    {
        var (text, colour) = _engine.State switch
        {
            EngineState.Running => ("Ready: friends hear you and your memes", "Good"),
            EngineState.NoCable => ("Almost there: the virtual microphone is missing", "Warn"),
            EngineState.NoMic => ("No microphone found. Plug one in", "Warn"),
            _ => ("Connecting to your sound devices…", "Warn"),
        };
        StatusText.Text = text;
        Dot.Fill = (Brush)FindResource(colour);

        bool noCable = _engine.State == EngineState.NoCable;
        bool cableIsDefault = !noCable && _engine.CableIsWindowsOutput;
        Banner.Visibility = noCable || cableIsDefault ? Visibility.Visible : Visibility.Collapsed;
        BannerButton.Content = noCable ? "Open download page" : "Open sound settings";
        BannerButton.Tag = noCable ? CableUrl : "ms-settings:sound";
        BannerText.Text = noCable
            ? "Discord needs a free virtual microphone called VB-Cable. Install it as administrator, restart your PC, then open MemeBoard again."
            : "Windows is playing all PC sound into the virtual microphone, so friends may hear themselves. Set your headphones as the Windows output.";
    }

    private void OnBannerButton(object sender, RoutedEventArgs e) => Open((string)BannerButton.Tag);

    private void OnDiscordHelp(object sender, RoutedEventArgs e) => new DiscordHelpWindow { Owner = this }.ShowDialog();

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
