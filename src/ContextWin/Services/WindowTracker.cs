using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.Services;

/// <summary>
/// Tracks the global most-recently-used (MRU) order of top-level windows by observing
/// foreground-window changes. The switcher's own panel never takes focus, so it never
/// enters this list.
/// </summary>
public sealed class WindowTracker : IWindowTracker
{
    private readonly List<IntPtr> _mru = new(128);
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private readonly NativeMethods.WinEventDelegate _callback;
    private IntPtr _hook;
    private bool _disposed;

    public WindowTracker()
    {
        _callback = OnForegroundChanged;
        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _callback,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);

        ObserveForeground();
    }

    private void OnForegroundChanged(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild,
        uint eventThread, uint eventTime)
    {
        if (hwnd == IntPtr.Zero) return;
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == _ownProcessId) return; // never let our own windows enter the MRU
        Promote(hwnd);
    }

    /// <summary>Promotes the current foreground window if it is not one of ours.</summary>
    public void ObserveForeground()
    {
        IntPtr foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return;
        NativeMethods.GetWindowThreadProcessId(foreground, out uint pid);
        if (pid == _ownProcessId) return;
        Promote(foreground);
    }

    public void Promote(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        int index = _mru.IndexOf(hwnd);
        if (index >= 0) _mru.RemoveAt(index);
        _mru.Insert(0, hwnd);
        if (_mru.Count > 512) _mru.RemoveRange(512, _mru.Count - 512);
    }

    /// <summary>
    /// Orders an enumeration snapshot by MRU. Windows never seen before keep their enumeration
    /// (z-order) order after the known ones. Call <see cref="ObserveForeground"/> first if the
    /// foreground may have changed without the event being delivered yet.
    /// </summary>
    public List<WindowInfo> Order(IReadOnlyList<WindowInfo> windows)
    {
        var byHandle = new Dictionary<IntPtr, WindowInfo>(windows.Count);
        foreach (var window in windows) byHandle[window.Handle] = window;

        var ordered = new List<WindowInfo>(windows.Count);
        var added = new HashSet<IntPtr>();

        foreach (IntPtr handle in _mru)
        {
            if (byHandle.TryGetValue(handle, out var window) && added.Add(handle))
            {
                ordered.Add(window);
            }
        }

        foreach (var window in windows)
        {
            if (added.Add(window.Handle)) ordered.Add(window);
        }

        // Forget handles of windows that no longer exist.
        _mru.RemoveAll(h => !NativeMethods.IsWindow(h));

        return ordered;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_hook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
