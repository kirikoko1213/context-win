using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.Services;

public readonly record struct SystemShortcuts(bool AltTab, bool WinTab, bool BlockWinStart = false)
{
    internal SwitchMode? Match(uint modifiers) => modifiers switch
    {
        HotkeyGesture.ModAlt when AltTab => SwitchMode.AllWindows,
        HotkeyGesture.ModWin when WinTab => SwitchMode.SameApp,
        _ => null
    };
}

/// <summary>Keep the low-level callback off the UI thread, even while enumerating windows.</summary>
internal sealed class SystemTabHook : IDisposable
{
    private const int Tab = 0x09;
    private const int WhKeyboardLl = 13;
    private readonly HookProc _callback;
    private readonly Action<SwitchMode, uint> _press;
    private readonly Action _cancel;
    private readonly TaskCompletionSource<int> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Dispatcher? _pump;
    private SystemShortcuts _options;
    private uint _sessionModifier;
    private int _standaloneWin;
    private bool _tabCaptured;
    private bool _escapeCaptured;

    internal SystemTabHook(Action<SwitchMode, uint> press, Action cancel)
    {
        _callback = Filter;
        _press = press;
        _cancel = cancel;
    }

    internal int Start()
    {
        new Thread(Run) { IsBackground = true, Name = "ContextWin system shortcuts" }.Start();
        return _ready.Task.GetAwaiter().GetResult();
    }

    internal void Configure(SystemShortcuts options) => _pump!.Invoke(() =>
    {
        _options = options;
        _standaloneWin = 0;
        if (options.Match(_sessionModifier) == null) _sessionModifier = 0;
    });

    private void Run()
    {
        _pump = Dispatcher.CurrentDispatcher;
        nint hook = SetWindowsHookExW(WhKeyboardLl, _callback, GetModuleHandleW(null), 0);
        if (hook == 0)
        {
            _ready.SetResult(Marshal.GetLastWin32Error());
            return;
        }

        _ready.SetResult(0);
        try { Dispatcher.Run(); }
        finally { UnhookWindowsHookEx(hook); }
    }

    internal static uint Modifiers(Func<int, bool> down)
    {
        uint result = 0;
        if (down(NativeMethods.VK_LMENU) || down(NativeMethods.VK_RMENU)) result |= HotkeyGesture.ModAlt;
        if (down(NativeMethods.VK_LWIN) || down(NativeMethods.VK_RWIN)) result |= HotkeyGesture.ModWin;
        if (down(NativeMethods.VK_LCONTROL) || down(NativeMethods.VK_RCONTROL)) result |= HotkeyGesture.ModControl;
        if (down(NativeMethods.VK_LSHIFT) || down(NativeMethods.VK_RSHIFT)) result |= HotkeyGesture.ModShift;
        return result;
    }

    private nint Filter(int code, nint message, nint data)
    {
        if (code == 0)
        {
            int key = Marshal.ReadInt32(data);
            bool up = message == 0x101 || message == 0x105; // WM_KEYUP / WM_SYSKEYUP
            if (Consume(key, up)) return 1;
        }
        return CallNextHookEx(0, code, message, data);
    }

    // An unassigned key makes Windows treat Alt/Win as used in a chord.
    // Keep the actual modifier down/up visible to Windows and other shortcuts.
    private static void MaskMenu()
    {
        const byte mask = 0xE8;
        keybd_event(mask, 0, 0, 0);
        keybd_event(mask, 0, 2, 0);
    }

    private bool Consume(int key, bool up)
    {
        if (_options.BlockWinStart)
        {
            if (!up && key is NativeMethods.VK_LWIN or NativeMethods.VK_RWIN)
            {
                if (!KeyState.IsKeyDown(key))
                    _standaloneWin = Modifiers(KeyState.IsKeyDown) == 0 ? key : 0;
            }
            else if (up && key == _standaloneWin && key != 0)
            {
                // Queue the mask before replaying Win-up. Clear first so the replay passes through.
                _standaloneWin = 0;
                MaskMenu();
                keybd_event((byte)key, 0, 3, 0); // EXTENDEDKEY | KEYUP
                return true;
            }
            else if (!up)
            {
                _standaloneWin = 0;
            }
        }

        if (key == Tab)
        {
            if (up)
            {
                bool captured = _tabCaptured;
                _tabCaptured = false;
                return captured;
            }

            uint modifiers = Modifiers(KeyState.IsKeyDown);
            if (_options.Match(modifiers) is not { } mode) return _tabCaptured;
            if (_sessionModifier != modifiers)
            {
                MaskMenu();
            }
            _sessionModifier = modifiers;
            _tabCaptured = true;
            _press(mode, modifiers);
            return true;
        }

        if (key == NativeMethods.VK_ESCAPE && (_escapeCaptured || (!up && _sessionModifier != 0)))
        {
            if (!up && !_escapeCaptured) _cancel(); // Avoid native Alt+Esc.
            _escapeCaptured = !up;
            return true;
        }

        if (up && ((_sessionModifier == HotkeyGesture.ModAlt && key is NativeMethods.VK_LMENU or NativeMethods.VK_RMENU)
            || (_sessionModifier == HotkeyGesture.ModWin && key is NativeMethods.VK_LWIN or NativeMethods.VK_RWIN)))
            _sessionModifier = 0;

        return false;
    }

    public void Dispose() => _pump?.InvokeShutdown();

    private delegate nint HookProc(int code, nint message, nint data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int type, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
}
