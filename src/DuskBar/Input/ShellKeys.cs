using System.Runtime.InteropServices;

namespace DuskBar.Input;

/// <summary>Sends Windows shortcuts (Win+W, ...) to open shell panels DuskBar doesn't rebuild.</summary>
internal static class ShellKeys
{
    public const ushort LWin = 0x5B;
    public const ushort W = 0x57;
    public const ushort Space = 0x20;

    /// <summary>An unassigned key; pressing it between Win down and up stops Windows opening Start.</summary>
    public const ushort MaskKey = 0xE8;

    private const uint InputKeyboard = 1;
    private const uint KeyUp = 0x2;

    public static void Send(params ushort[] keys)
    {
        var inputs = new INPUT[keys.Length * 2];
        for (int i = 0; i < keys.Length; i++)
        {
            inputs[i] = Key(keys[i], 0);
            inputs[inputs.Length - 1 - i] = Key(keys[i], KeyUp);
        }

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void SendUp(ushort key) => SendInput(1, [Key(key, KeyUp)], Marshal.SizeOf<INPUT>());

    public static void Tap(ushort key) => SendInput(2, [Key(key, 0), Key(key, KeyUp)], Marshal.SizeOf<INPUT>());

    // The Win keys are extended keys; without the flag some apps see a different key.
    private static INPUT Key(ushort vk, uint flags) => new()
    {
        type = InputKeyboard,
        ki = new KEYBDINPUT { wVk = vk, dwFlags = flags | (vk is 0x5B or 0x5C ? ExtendedKey : 0) },
    };

    private const uint ExtendedKey = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    // Sized to the largest union member (MOUSEINPUT) so Marshal.SizeOf matches what SendInput expects.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);
}
