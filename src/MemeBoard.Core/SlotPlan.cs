namespace MemeBoard.Core;

/// <summary>
/// Windows has numbered places where a sound effect can be attached to a microphone:
/// 1 and 2 (older style), 5 to 7 (newer) and 13 to 15 (newest, lists of effects).
/// Windows uses only the newest style it finds on a microphone.
/// </summary>
public static class SlotPlan
{
    public static readonly int[] All = [1, 2, 5, 6, 7, 13, 14, 15];

    /// <summary>
    /// The places worth trying, best first. An occupied place is never used, and neither is
    /// an empty one that would switch off somebody else's effect. Place 2 is never used:
    /// it can stop the whole microphone. Place 7 is last because voice clean-up runs after it.
    /// </summary>
    public static int[] Order(IReadOnlyCollection<int> used)
    {
        if (used.Any(n => n >= 13)) return [];
        if (used.Any(n => n >= 5)) return [.. new[] { 5, 6, 7 }.Except(used)];
        if (used.Count > 0) return [.. new[] { 1 }.Except(used)];
        return [5, 1, 6, 7];
    }
}
