using System.Text.Json.Serialization;

namespace MemeBoard.Core;

/// <summary>A physical key. Scan codes stay the same whether Num Lock is on or off.</summary>
public readonly record struct HotKey(ushort ScanCode, bool Extended);

/// <summary>How memes reach Discord: inside the user's own microphone, or through VB-Cable.</summary>
public enum Route { InMic, Cable }

public enum SoundSource { BuiltIn, Added, Folder }

/// <param name="FileName">Full path for <see cref="SoundSource.Folder"/>, otherwise just a file name.</param>
public sealed record SoundEntry(string Id, string Name, string FileName, SoundSource Source, HotKey? Key)
{
    /// <summary>True while a file from the user's folder cannot be found.</summary>
    [JsonIgnore] public bool Missing { get; set; }
}

public sealed class AppSettings
{
    public List<SoundEntry> Sounds { get; set; } = [];
    public List<string> RemovedBuiltIns { get; set; } = [];
    public string? SoundsFolder { get; set; }
    /// <summary>Null until the user chooses.</summary>
    public Route? Route { get; set; }
    public string? MicId { get; set; }
    public string? CableId { get; set; }
    public string? MonitorId { get; set; }
    public float MemeVolume { get; set; } = 0.7f;
    public bool HearMemes { get; set; } = true;
    public HotKey StopKey { get; set; } = new(0x52, false); // Num 0
    public bool HoldTalkKey { get; set; }
    public HotKey? TalkKey { get; set; }
}
