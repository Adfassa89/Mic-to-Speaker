using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using MemeBoard.Core;

namespace MemeBoard.App;

/// <summary>
/// Hears key presses while another program, such as a game, is in front. It only
/// listens: the key still reaches the game, and nothing is added to the game.
/// </summary>
public sealed class RawKeyListener
{
    private const int WmInput = 0x00FF;
    private const uint InputSink = 0x100, RidInput = 0x10000003;
    private const ushort Break = 1, E0 = 2, E1 = 4;

    public event Action<HotKey>? Down;
    public event Action<HotKey>? Up;

    public RawKeyListener(HwndSource source)
    {
        source.AddHook(Hook);
        var keyboard = new RawInputDevice { UsagePage = 1, Usage = 6, Flags = InputSink, Target = source.Handle };
        if (!RegisterRawInputDevices([keyboard], 1, (uint)Marshal.SizeOf<RawInputDevice>())) throw new Win32Exception();
    }

    /// <summary>Returns the key and whether it went down, or null for events to ignore.</summary>
    public static (HotKey Key, bool Down)? Decode(ushort makeCode, ushort flags, ushort virtualKey, nint device)
    {
        // No device means another program simulated the press, for example our own talk key.
        if (device == 0 || makeCode == 0 || virtualKey == 0xFF || (flags & E1) != 0) return null;
        return (new HotKey(makeCode, (flags & E0) != 0), (flags & Break) == 0);
    }

    private nint Hook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WmInput) return 0;
        uint size = (uint)Marshal.SizeOf<RawKeyboardInput>();
        if (GetRawInputData(lParam, RidInput, out var input, ref size, (uint)Marshal.SizeOf<RawInputHeader>()) == uint.MaxValue
            || input.Header.Type != 1) return 0;
        if (Decode(input.MakeCode, input.Flags, input.VirtualKey, input.Header.Device) is { } e)
            (e.Down ? Down : Up)?.Invoke(e.Key);
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice { public ushort UsagePage, Usage; public uint Flags; public nint Target; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader { public uint Type, Size; public nint Device, WParam; }

    // The unused space at the end makes room for the larger mouse variant of this structure.
    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboardInput
    {
        public RawInputHeader Header;
        public ushort MakeCode, Flags, Reserved, VirtualKey;
        public uint Message, ExtraInformation;
        public ulong Unused;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(nint input, uint command, out RawKeyboardInput data, ref uint size, uint headerSize);
}
