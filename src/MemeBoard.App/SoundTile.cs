using System.ComponentModel;
using System.Runtime.CompilerServices;
using MemeBoard.Core;

namespace MemeBoard.App;

/// <summary>What one sound looks like in the list.</summary>
public sealed class SoundTile(string id) : INotifyPropertyChanged
{
    private string _name = "", _keyText = "", _error = "";
    private bool _isFolder;

    public string Id { get; } = id;
    public string Name { get => _name; private set => Set(ref _name, value); }
    public string KeyText { get => _keyText; private set => Set(ref _keyText, value); }
    public string Error { get => _error; set { Set(ref _error, value); Notify(nameof(HasError)); } }
    public bool HasError => _error.Length > 0;
    public string RemoveText => _isFolder ? "Clear key and name" : "Remove from list";

    public void Show(SoundEntry sound, bool capturing)
    {
        _isFolder = sound.Source == SoundSource.Folder;
        Name = sound.Name;
        KeyText = capturing ? "Press a key…" : sound.Key is { } k ? KeyNames.Of(k) : "Set key";
        Notify(nameof(RemoveText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Notify(string? property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    private void Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Notify(property);
    }
}
