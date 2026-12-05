using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DuskBar.Input;

/// <summary>
/// Low-level keyboard hook for Win (alone → DuskBar Start) and Win+1..9 / Shift+Win+1..9 (task buttons).
/// Every keypress on the system passes through it, so it lives on its own thread (never waits on the UI)
/// and is fully uninstalled while a fullscreen app runs, so it cannot add input lag to games.
/// </summary>
internal sealed class WinKeyHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    private const int WM_APP_INSTALL = 0x8001, WM_APP_REMOVE = 0x8002, WM_QUIT = 0x12;
    private const uint LLKHF_INJECTED = 0x10;
    private const int VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_SHIFT = 0x10, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_1 = 0x31, VK_9 = 0x39;

    private readonly Dispatcher _ui;
    private readonly Thread _thread;
    private readonly HookProc _proc;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private IntPtr _hook;
    private bool _installed;
    private bool _winDown, _combo, _swallowWinUp;

    public WinKeyHook(Dispatcher ui)
    {
        _ui = ui;
        _proc = HookCallback; // Held in a field so the GC never collects the delegate Windows calls.
        _thread = new Thread(Run) { IsBackground = true, Name = "DuskBar key hook" };
        _thread.Start();
        _ready.Wait();
    }

    /// <summary>Raised on the UI thread when Win is pressed and released alone.</summary>
    public event Action? WinAlone;

    /// <summary>Raised on the UI thread for Win+1..9 (index 0..8); the flag is true when Shift was held.</summary>
    public event Action<int, bool>? WinNumber;

    public volatile bool HandleWinAlone;
    public volatile bool HandleWinNumbers;

    /// <summary>Installs or removes the hook. Cheap to call repeatedly.</summary>
    public void SetActive(bool active)
    {
        if (active != _installed)
        {
            _installed = active;
            PostThreadMessage(_threadId, (uint)(active ? WM_APP_INSTALL : WM_APP_REMOVE), IntPtr.Zero, IntPtr.Zero);
        }
    }

    public void Dispose()
    {
        PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000);
    }

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // Creates this thread's message queue before anyone posts to it.
        _ready.Set();

        while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.message == WM_APP_INSTALL && _hook == IntPtr.Zero)
            {
                _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
                _winDown = _combo = _swallowWinUp = false;
            }
            else if (msg.message == WM_APP_REMOVE && _hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }

        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
        }
    }

    private IntPtr HookCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0)
        {
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        var key = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
        if ((key.flags & LLKHF_INJECTED) != 0)
        {
            // Our own SendInput (and other tools'): never interpret.
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        int message = (int)wParam;
        bool down = message is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool up = message is WM_KEYUP or WM_SYSKEYUP;
        bool isWin = key.vkCode is VK_LWIN or VK_RWIN;

        if (isWin && down)
        {
            if (!_winDown)
            {
                _winDown = true;
                _combo = _swallowWinUp = false;
            }
        }
        else if (isWin && up && _winDown)
        {
            _winDown = false;
            bool alone = !_combo && HandleWinAlone;
            if (alone || _swallowWinUp)
            {
                // Windows opens Start when Win goes up with no key seen in between. Hide this Win-up
                // and replay it after a dummy key, so Windows Start stays shut.
                ShellKeys.Tap(ShellKeys.MaskKey);
                ShellKeys.SendUp((ushort)key.vkCode);
                if (alone)
                {
                    _ui.BeginInvoke(() => WinAlone?.Invoke());
                }

                return 1;
            }
        }
        else if (down && _winDown && key.vkCode is not (VK_SHIFT or VK_LSHIFT or VK_RSHIFT))
        {
            _combo = true;
            if (HandleWinNumbers && key.vkCode is >= VK_1 and <= VK_9)
            {
                bool shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
                int index = (int)key.vkCode - VK_1;
                _ui.BeginInvoke(() => WinNumber?.Invoke(index, shift));
                _swallowWinUp = true;
                return 1; // Explorer never sees it.
            }
        }

        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr hMod, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
}
