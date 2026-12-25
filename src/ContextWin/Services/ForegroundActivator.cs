using ContextWin.Interop;

namespace ContextWin.Services;

/// <summary>
/// Brings a target window to the foreground, restoring it first when minimized.
/// The application always runs elevated (requireAdministrator), so ShowWindow and
/// SetForegroundWindow are not restricted by UIPI for windows of other elevated processes.
/// </summary>
public static class ForegroundActivator
{
    public static bool Activate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return false;

        if (NativeMethods.IsIconic(hwnd))
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        }
        else
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
        }

        if (NativeMethods.GetForegroundWindow() == hwnd) return true;

        NativeMethods.SetForegroundWindow(hwnd);
        if (NativeMethods.GetForegroundWindow() == hwnd) return true;

        // Foreground lock fallback: attach to the current foreground thread's input queue.
        IntPtr foreground = NativeMethods.GetForegroundWindow();
        uint foregroundThread = foreground != IntPtr.Zero
            ? NativeMethods.GetWindowThreadProcessId(foreground, out _)
            : 0;
        uint currentThread = NativeMethods.GetCurrentThreadId();
        bool attached = false;

        try
        {
            if (foregroundThread != 0 && foregroundThread != currentThread)
            {
                attached = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
            }

            NativeMethods.BringWindowToTop(hwnd);
            NativeMethods.SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached)
            {
                NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
            }
        }

        if (NativeMethods.GetForegroundWindow() == hwnd) return true;

        // Last resort.
        NativeMethods.SwitchToThisWindow(hwnd, true);
        return NativeMethods.GetForegroundWindow() == hwnd;
    }
}
