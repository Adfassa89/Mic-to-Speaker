using MemeBoard.Core;

namespace MemeBoard.App;

public static class BuiltInSounds
{
    public static IReadOnlyList<SoundEntry> All { get; } =
    [
        New("holy-shit", "Holy shit", 0x4F),       // Num 1
        New("airhorn", "Airhorn", 0x50),           // Num 2
        New("sad-trombone", "Sad trombone", 0x51), // Num 3
        New("ba-dum-tss", "Ba dum tss", 0x4B),     // Num 4
        New("oh-my-god", "Oh my god", 0x4C),       // Num 5
        New("get-rekt", "Get rekt", 0x4D),         // Num 6
        New("run-away", "Run away", 0x47),         // Num 7
        New("wrong-buzzer", "Wrong buzzer", 0x48), // Num 8
        New("victory", "Victory", 0x49),           // Num 9
        New("are-you-kidding-me", "Are you kidding me"),
        New("nice-one", "Nice one"),
        New("good-game", "Good game"),
        New("dramatic-sting", "Dramatic sting"),
        New("boing", "Boing"),
        New("crickets", "Crickets"),
    ];

    private static SoundEntry New(string id, string name, ushort scanCode = 0) =>
        new(id, name, id, SoundSource.BuiltIn, scanCode == 0 ? null : new HotKey(scanCode, false));
}
