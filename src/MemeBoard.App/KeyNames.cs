using System.Runtime.InteropServices;
using MemeBoard.Core;

namespace MemeBoard.App;

public static class KeyNames
{
    private static readonly Dictionary<ushort, string> NumPad = new()
    {
        [0x52] = "Num 0", [0x4F] = "Num 1", [0x50] = "Num 2", [0x51] = "Num 3", [0x4B] = "Num 4", [0x4C] = "Num 5",
        [0x4D] = "Num 6", [0x47] = "Num 7", [0x48] = "Num 8", [0x49] = "Num 9", [0x53] = "Num .",
        [0x37] = "Num *", [0x4A] = "Num -", [0x4E] = "Num +",
    };

    public static string Of(HotKey key)
    {
        if (!key.Extended && NumPad.TryGetValue(key.ScanCode, out var name)) return name;
        var text = new char[64];
        int n = GetKeyNameText((key.ScanCode << 16) | (key.Extended ? 1 << 24 : 0), text, text.Length);
        return n > 0 ? new string(text, 0, n) : $"Key {key.ScanCode}";
    }

    [DllImport("user32.dll", EntryPoint = "GetKeyNameTextW", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameText(int lParam, [Out] char[] text, int size);
}
