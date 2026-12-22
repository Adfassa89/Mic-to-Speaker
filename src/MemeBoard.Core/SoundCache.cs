namespace MemeBoard.Core;

/// <summary>
/// Keeps decoded sounds in memory. Sounds with a hotkey stay for good; of the
/// others only the few most recently used are kept. Used from the UI thread only.
/// </summary>
public sealed class SoundCache(Func<SoundEntry, float[]> load, int spare)
{
    private sealed record Item(string Id, bool Keyed, Task<float[]> Samples);

    private readonly List<Item> _items = []; // most recently used last

    public Task<float[]> Get(SoundEntry sound)
    {
        int i = _items.FindIndex(x => x.Id == sound.Id);
        Task<float[]>? samples = null;
        if (i >= 0)
        {
            samples = _items[i].Samples;
            _items.RemoveAt(i);
        }
        if (samples is null || samples.IsFaulted) samples = Task.Run(() => load(sound));

        _items.Add(new Item(sound.Id, sound.Key is not null, samples));
        if (_items.Count(x => !x.Keyed) > spare) _items.RemoveAt(_items.FindIndex(x => !x.Keyed));
        return samples;
    }

    public void Forget(string id) => _items.RemoveAll(x => x.Id == id);
}
