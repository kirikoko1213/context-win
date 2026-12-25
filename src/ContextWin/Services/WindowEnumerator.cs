using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.Services;

/// <summary>Enumerates switchable top-level windows in z-order (top-most first).</summary>
public sealed class WindowEnumerator : IWindowEnumerator
{
    private readonly uint _ownProcessId;

    /// <param name="excludeOwnProcess">Production default excludes this program's own windows.</param>
    public WindowEnumerator(bool excludeOwnProcess = true)
    {
        _ownProcessId = excludeOwnProcess ? (uint)Environment.ProcessId : 0;
    }

    private static readonly HashSet<string> ExcludedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
        "ApplicationManager_ImmersiveShellWindow",
        "MultitaskingViewFrame",
        "ForegroundStaging",
        "WindowsInputExperience",
        "NarratorHelperWindow",
        "NativeHWNDHost",
    };

    public List<WindowInfo> Enumerate()
    {
        var windows = new List<WindowInfo>(32);

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (hwnd == IntPtr.Zero) return true;
            if (!NativeMethods.IsWindowVisible(hwnd)) return true;

            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || (_ownProcessId != 0 && pid == _ownProcessId)) return true;

            int titleLength = NativeMethods.GetWindowTextLengthW(hwnd);
            if (titleLength <= 0) return true;

            // UWP ghost windows / windows on other virtual desktops are cloaked by DWM.
            if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0
                && cloaked != 0)
            {
                return true;
            }

            long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;

            string className = GetClassName(hwnd);
            if (ExcludedClasses.Contains(className)) return true;

            if (!NativeMethods.IsIconic(hwnd))
            {
                if (!NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT rect)) return true;
                if (rect.Width <= 0 || rect.Height <= 0) return true;
            }

            string title = GetWindowText(hwnd, titleLength);
            if (string.IsNullOrWhiteSpace(title)) return true;

            windows.Add(new WindowInfo
            {
                Handle = hwnd,
                Title = title,
                ProcessId = pid,
                ClassName = className,
            });
            return true;
        }, IntPtr.Zero);

        return windows;
    }

    private static string GetWindowText(IntPtr hwnd, int lengthHint)
    {
        int capacity = Math.Max(lengthHint + 2, 64);
        var buffer = new char[capacity];
        int copied = NativeMethods.GetWindowTextW(hwnd, buffer, buffer.Length);
        if (copied <= 0) return string.Empty;
        return new string(buffer, 0, Math.Min(copied, buffer.Length));
    }

    public static string GetClassName(IntPtr hwnd)
    {
        var buffer = new char[256];
        int copied = NativeMethods.GetClassNameW(hwnd, buffer, buffer.Length);
        if (copied <= 0) return string.Empty;
        return new string(buffer, 0, Math.Min(copied, buffer.Length));
    }
}
