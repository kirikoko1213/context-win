using System.Runtime.InteropServices;
using System.Windows.Interop;
using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.Services;

/// <summary>
/// Registers two ordinary global hotkeys through RegisterHotKey. No keyboard hooks are used.
/// </summary>
public sealed class HotkeyService : IHotkeySource, IDisposable
{
    private const int IdAllWindows = 1;
    private const int IdSameApp = 2;

    private readonly HwndSource _source;
    private readonly IntPtr _hwnd;
    private HotkeyGesture? _allWindows;
    private HotkeyGesture? _sameApp;
    private bool _disposed;

    /// <summary>Raised on the UI thread when one of the registered hotkeys is pressed (including auto-repeat).</summary>
    public event Action<SwitchMode>? Pressed;

    public HotkeyService()
    {
        var parameters = new HwndSourceParameters("ContextWinHotkeySink")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE: message-only window
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        _hwnd = _source.Handle;
    }

    public HotkeyGesture? GestureFor(SwitchMode mode) =>
        mode == SwitchMode.AllWindows ? _allWindows : _sameApp;

    public HotkeyGesture? AllWindowsGesture => _allWindows;
    public HotkeyGesture? SameAppGesture => _sameApp;

    /// <summary>
    /// Atomically replaces both hotkeys. On failure the previous registration is restored
    /// and <paramref name="error"/> describes the problem in user-facing Chinese.
    /// </summary>
    public bool TrySetHotkeys(HotkeyGesture allWindows, HotkeyGesture sameApp, out string? error)
    {
        error = null;

        if (!allWindows.IsValid || !sameApp.IsValid)
        {
            error = "热键格式无效，需要一个修饰键（Ctrl / Shift / Alt / Win）加一个普通按键。";
            return false;
        }

        if (allWindows == sameApp)
        {
            error = "两个模式的热键不能相同。";
            return false;
        }

        HotkeyGesture? oldAll = _allWindows;
        HotkeyGesture? oldSame = _sameApp;

        UnregisterAll();

        if (!Register(IdAllWindows, allWindows, out error))
        {
            Restore(oldAll, oldSame);
            return false;
        }

        if (!Register(IdSameApp, sameApp, out error))
        {
            NativeMethods.UnregisterHotKey(_hwnd, IdAllWindows);
            Restore(oldAll, oldSame);
            return false;
        }

        _allWindows = allWindows;
        _sameApp = sameApp;
        return true;
    }

    private void Restore(HotkeyGesture? oldAll, HotkeyGesture? oldSame)
    {
        _allWindows = null;
        _sameApp = null;
        if (oldAll is { } a && Register(IdAllWindows, a, out _)) _allWindows = a;
        if (oldSame is { } b && Register(IdSameApp, b, out _)) _sameApp = b;
    }

    private bool Register(int id, HotkeyGesture gesture, out string? error)
    {
        error = null;
        if (NativeMethods.RegisterHotKey(_hwnd, id, gesture.Modifiers, gesture.VirtualKey))
        {
            return true;
        }

        int err = Marshal.GetLastWin32Error();
        error = err == 1409
            ? $"热键 {gesture.Display} 已被系统或其他程序占用，请换一个组合。"
            : $"无法注册热键 {gesture.Display}（Win32 错误 {err}），请换一个组合。";
        return false;
    }

    private void UnregisterAll()
    {
        NativeMethods.UnregisterHotKey(_hwnd, IdAllWindows);
        NativeMethods.UnregisterHotKey(_hwnd, IdSameApp);
        _allWindows = null;
        _sameApp = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == IdAllWindows)
            {
                handled = true;
                Pressed?.Invoke(SwitchMode.AllWindows);
            }
            else if (id == IdSameApp)
            {
                handled = true;
                Pressed?.Invoke(SwitchMode.SameApp);
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
