using System.Text.Json;

namespace MemeBoard.Core;

public sealed class SettingsStore(string folder)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _file = Path.Combine(folder, "settings.json");

    public AppSettings Load()
    {
        if (!File.Exists(_file)) return new AppSettings();
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file));
            if (s?.Sounds is null || s.RemovedBuiltIns is null
                || s.Sounds.Any(x => x?.Id is null || x.Name is null || x.FileName is null))
                throw new JsonException("Settings are incomplete.");
            s.MemeVolume = Math.Clamp(s.MemeVolume, 0f, 1f);
            return s;
        }
        catch (JsonException)
        {
            File.Copy(_file, Path.Combine(folder, "settings.bad.json"), overwrite: true);
            return new AppSettings();
        }
    }

    /// <summary>Writes a new file first and then swaps it in, so a crash cannot leave half a file.</summary>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, "settings.tmp");
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, _file, overwrite: true);
    }
}
