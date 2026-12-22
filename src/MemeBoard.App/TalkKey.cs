using System.Runtime.InteropServices;
using MemeBoard.Core;

namespace MemeBoard.App;

/// <summary>Holds the user's push-to-talk key down while a sound plays, and always lets go.</summary>
public sealed class TalkKey(Action<HotKey, bool> send)
{
    private readonly HashSet<HotKey> _userHolds = [];
    private HotKey? _held;

    public TalkKey() : this(SendKey) { }

    public void Update(bool shouldHold, HotKey? key)
    {
        var wanted = shouldHold ? key : null;
        if (wanted == _held) return;
        Release();
        if (wanted is { } k)
        {
            if (!_userHolds.Contains(k)) send(k, true);
            _held = k;
        }
    }

    public void Release()
    {
        if (_held is { } k && !_userHolds.Contains(k)) send(k, false); // else the user is still talking
        _held = null;
    }

    /// <summary>Tells this class about real key presses, so it never lets go of a key the user is holding.</summary>
    public void UserDown(HotKey key) => _userHolds.Add(key);

    public void UserUp(HotKey key)
    {
        _userHolds.Remove(key);
        if (_held == key) send(key, true); // the user let go, but the sound is still playing
    }

    private static void SendKey(HotKey key, bool down)
    {
        const uint extended = 1, keyUp = 2, scanCode = 8;
        var input = new Input
        {
            Type = 1,
            Scan = key.ScanCode,
            Flags = scanCode | (key.Extended ? extended : 0) | (down ? 0 : keyUp),
        };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    // Windows' INPUT structure for 64-bit programs, showing only the keyboard part.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort VirtualKey;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public uint Time;
        [FieldOffset(24)] public nint ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
