using MemeBoard.Core;

namespace MemeBoard.App;

public sealed record Banner(string Text, string Button, string Target);

/// <summary>What the window says about each situation.</summary>
public static class Messages
{
    public const string SetupTarget = "setup";
    private const string SoundSettings = "ms-settings:sound";

    public static (string Text, string Colour) Status(EngineState state, bool headphonesMissing) => state switch
    {
        EngineState.Running when headphonesMissing => ("Friends hear you, but your headphones aren't connected", "Warn"),
        EngineState.Running => ("Ready: friends hear you and your memes", "Good"),
        EngineState.NoCable => ("Almost there: the virtual microphone is missing", "Warn"),
        EngineState.NoMic => ("No microphone found. Plug one in", "Warn"),
        EngineState.MicMissing => ("Your microphone isn't connected. Plug it in or choose another", "Warn"),
        EngineState.MicBlocked => ("Windows is blocking your microphone", "Warn"),
        EngineState.NeedsSetup => ("Almost there: set up your microphone", "Warn"),
        EngineState.NeedsRepair => ("Your microphone needs a quick repair", "Warn"),
        EngineState.EnhancementsOff => ("A Windows sound setting is off", "Warn"),
        EngineState.MicOccupied => ("This microphone can't be used directly", "Warn"),
        _ => ("Connecting to your sound devices…", "Warn"),
    };

    public static Banner? Banner(EngineState state, bool cableIsWindowsOutput) => state switch
    {
        EngineState.NeedsSetup => new("MemeBoard isn't set up on this microphone yet. It takes about a minute.", "Set up", SetupTarget),
        EngineState.NeedsRepair => new("MemeBoard needs to be added to your microphone again. This can happen after an update.", "Repair", SetupTarget),
        EngineState.EnhancementsOff => new("Turn on “Audio enhancements” for this microphone in Windows' sound settings.", "Open sound settings", SoundSettings),
        EngineState.MicOccupied => new("Other sound software already uses this microphone. Choose another microphone, or use VB-Cable instead.", "Show options", SetupTarget),
        EngineState.NoCable => new("VB-Cable isn't installed. Install it as administrator, restart your PC, then open MemeBoard again. Or click Microphone setup to do without it.",
            "Open download page", "https://vb-audio.com/Cable/"),
        EngineState.MicBlocked => new("In Windows' privacy settings, turn on Microphone access and “Let desktop apps access your microphone”.",
            "Open privacy settings", "ms-settings:privacy-microphone"),
        _ when cableIsWindowsOutput => new("Windows is playing all PC sound into the virtual microphone, so friends may hear themselves. Set your headphones as the Windows output.",
            "Open sound settings", SoundSettings),
        _ => null,
    };

    /// <summary>What to choose as Discord's Input Device.</summary>
    public static string DiscordInput(Route route, string? micName) =>
        route == Route.Cable ? "CABLE Output (VB-Audio Virtual Cable)" : micName ?? "your own microphone";
}
