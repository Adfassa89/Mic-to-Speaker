namespace MemeBoard.Core;

/// <summary>Rules for the sound list. Used from the UI thread only.</summary>
public sealed class SoundLibrary(AppSettings settings)
{
    private List<SoundEntry> Sounds => settings.Sounds;

    /// <summary>Adds starter sounds that are new to this user, without undoing the user's changes.</summary>
    public void MergeBuiltIns(IEnumerable<SoundEntry> builtIns)
    {
        foreach (var b in builtIns)
        {
            if (settings.RemovedBuiltIns.Contains(b.Id) || Sounds.Any(s => s.Id == b.Id)) continue;
            bool taken = b.Key is { } k && (k == settings.StopKey || k == settings.TalkKey || Sounds.Any(s => s.Key == k));
            Sounds.Add(taken ? b with { Key = null } : b);
        }
    }

    public SoundEntry Add(string name, string fileName)
    {
        var entry = new SoundEntry("added:" + Guid.NewGuid().ToString("N"), name, fileName, SoundSource.Added, null);
        Sounds.Add(entry);
        return entry;
    }

    public void Rename(string id, string name) => Update(id, s => s with { Name = name });

    /// <summary>Removes a sound. A sound from the user's folder only loses its key and custom name.</summary>
    public void Remove(string id)
    {
        int i = IndexOf(id);
        if (i < 0) return;
        var s = Sounds[i];
        if (s.Source == SoundSource.Folder)
        {
            Sounds[i] = s with { Key = null, Name = DefaultName(s.FileName) };
            return;
        }
        if (s.Source == SoundSource.BuiltIn) settings.RemovedBuiltIns.Add(id);
        Sounds.RemoveAt(i);
    }

    /// <summary>Gives a key to a sound, taking it from any other sound that had it.</summary>
    public void Assign(string id, HotKey? key)
    {
        if (key is { } k)
        {
            if (k == settings.StopKey) throw new InvalidOperationException("This key is already used for Stop all.");
            if (k == settings.TalkKey) throw new InvalidOperationException("This key is already your talk key.");
            FreeKey(k);
        }
        Update(id, s => s with { Key = key });
    }

    public void SetTalkKey(HotKey? key)
    {
        if (key is { } k)
        {
            if (k == settings.StopKey) throw new InvalidOperationException("This key is already used for Stop all.");
            FreeKey(k);
        }
        settings.TalkKey = key;
    }

    public void SetStopKey(HotKey key)
    {
        if (key == settings.TalkKey) throw new InvalidOperationException("This key is already your talk key.");
        FreeKey(key);
        settings.StopKey = key;
    }

    /// <summary>
    /// Makes the list match the user's folder. Files that vanished are kept as
    /// "missing" if the user gave them a key or a name, so nothing is lost.
    /// </summary>
    public void SyncFolder(IReadOnlyList<string> fullPaths)
    {
        var found = new HashSet<string>(fullPaths, StringComparer.OrdinalIgnoreCase);
        Sounds.RemoveAll(s => s.Source == SoundSource.Folder && !found.Contains(s.FileName)
                              && s.Key is null && s.Name == DefaultName(s.FileName));

        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in Sounds.Where(s => s.Source == SoundSource.Folder))
        {
            s.Missing = !found.Contains(s.FileName);
            known.Add(s.FileName);
        }
        foreach (var path in fullPaths)
            if (known.Add(path))
                Sounds.Add(new SoundEntry("folder:" + path, DefaultName(path), path, SoundSource.Folder, null));
    }

    private static string DefaultName(string path) => Path.GetFileNameWithoutExtension(path);

    private int IndexOf(string id) => Sounds.FindIndex(s => s.Id == id);

    private void Update(string id, Func<SoundEntry, SoundEntry> change)
    {
        int i = IndexOf(id);
        if (i >= 0) Sounds[i] = change(Sounds[i]);
    }

    private void FreeKey(HotKey key)
    {
        for (int i = 0; i < Sounds.Count; i++)
            if (Sounds[i].Key == key) Sounds[i] = Sounds[i] with { Key = null };
    }
}
