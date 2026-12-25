using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.Services;

/// <summary>
/// Resolves a window's program identity, localized display name and icon.
/// "Same program" follows the taskbar grouping rules: AppUserModelId when available
/// (mandatory for UWP apps hosted by ApplicationFrameHost), otherwise the executable path.
/// </summary>
public sealed class AppInfoResolver : IAppInfoResolver
{
    private static readonly Guid IidPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
    private static readonly Guid PKeyAppUserModelIdFmtid = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
    private const uint PKeyAppUserModelIdPid = 5;

    private readonly Dictionary<(IntPtr Handle, uint Pid), AppInfo> _windowCache = new();
    private readonly Dictionary<string, (string Name, ImageSource? Icon)> _identityCache = new();
    private readonly Dictionary<string, (string Name, ImageSource? Icon)> _shellAppCache = new();
    private ImageSource? _fallbackIcon;

    public AppInfo Resolve(WindowInfo window)
    {
        var key = (window.Handle, window.ProcessId);
        if (_windowCache.TryGetValue(key, out var cached)) return cached;

        AppInfo info;
        try
        {
            info = ResolveCore(window);
        }
        catch
        {
            info = new AppInfo
            {
                Identity = "hwnd:" + window.Handle,
                AppName = "未知程序",
                Icon = GetFallbackIcon(),
            };
        }

        if (_windowCache.Count > 1024) _windowCache.Clear();
        _windowCache[key] = info;
        return info;
    }

    private AppInfo ResolveCore(WindowInfo window)
    {
        uint pid = window.ProcessId;
        string exePath = GetProcessImagePath(pid);
        string exeName = Path.GetFileName(exePath);
        bool isFrameHost = exeName.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
        string? aumid = TryGetAppUserModelId(window.Handle);

        // UWP apps: the visible top-level window belongs to ApplicationFrameHost.exe; the real
        // app is identified by the frame's AppUserModelId (and its child CoreWindow's process).
        if (isFrameHost)
        {
            if (!string.IsNullOrEmpty(aumid))
            {
                var shell = ResolveShellApp(aumid);
                if (!string.IsNullOrEmpty(shell.Name))
                {
                    return new AppInfo
                    {
                        Identity = "aumid:" + aumid,
                        AppName = shell.Name,
                        Icon = shell.Icon ?? GetFallbackIcon(),
                    };
                }
            }

            uint hostedPid = FindHostedAppProcessId(window.Handle, pid);
            if (hostedPid != 0)
            {
                string hostedPath = GetProcessImagePath(hostedPid);
                if (hostedPath.Length > 0)
                {
                    string identity = "exe:" + hostedPath.ToLowerInvariant();
                    if (!_identityCache.TryGetValue(identity, out var hosted))
                    {
                        hosted = BuildFromExecutable(hostedPath);
                        _identityCache[identity] = hosted;
                    }

                    return new AppInfo { Identity = identity, AppName = hosted.Name, Icon = hosted.Icon ?? GetFallbackIcon() };
                }
            }

            if (!string.IsNullOrEmpty(aumid))
            {
                var shell = ResolveShellApp(aumid);
                if (!string.IsNullOrEmpty(shell.Name))
                {
                    return new AppInfo { Identity = "aumid:" + aumid, AppName = shell.Name, Icon = shell.Icon ?? GetFallbackIcon() };
                }
            }

            // Last resort: do not lump unrelated UWP apps together.
            return new AppInfo
            {
                Identity = "frame:" + window.Handle,
                AppName = "UWP 应用",
                Icon = GetFallbackIcon(),
            };
        }

        string identityKey;
        if (!string.IsNullOrEmpty(aumid))
        {
            identityKey = "aumid:" + aumid;
        }
        else if (exePath.Length > 0)
        {
            identityKey = "exe:" + exePath.ToLowerInvariant();
        }
        else
        {
            identityKey = "pid:" + pid;
        }

        if (!_identityCache.TryGetValue(identityKey, out var presentation))
        {
            if (exePath.Length > 0)
            {
                presentation = BuildFromExecutable(exePath);
            }
            else if (!string.IsNullOrEmpty(aumid))
            {
                presentation = ResolveShellApp(aumid);
            }

            if (string.IsNullOrEmpty(presentation.Name))
            {
                presentation = (exeName.Length > 0 ? Path.GetFileNameWithoutExtension(exeName) : "未知程序", null);
            }

            _identityCache[identityKey] = presentation;
        }

        return new AppInfo
        {
            Identity = identityKey,
            AppName = presentation.Name,
            Icon = presentation.Icon ?? GetFallbackIcon(),
        };
    }

    private (string Name, ImageSource? Icon) BuildFromExecutable(string exePath)
    {
        string name = string.Empty;
        try
        {
            var version = FileVersionInfo.GetVersionInfo(exePath);
            name = (version.FileDescription ?? string.Empty).Trim();
            if (name.Length == 0) name = (version.ProductName ?? string.Empty).Trim();
        }
        catch
        {
            // ignored: fall back to the file name
        }

        if (name.Length == 0)
        {
            name = Path.GetFileNameWithoutExtension(exePath);
        }

        if (name.Length == 0) name = "未知程序";

        var icon = LoadShellIconFromPath(exePath);
        return (name, icon);
    }

    private (string Name, ImageSource? Icon) ResolveShellApp(string aumid)
    {
        if (_shellAppCache.TryGetValue(aumid, out var cached)) return cached;

        string name = string.Empty;
        ImageSource? icon = null;
        IntPtr pidl = IntPtr.Zero;
        try
        {
            int hr = NativeMethods.SHParseDisplayName("shell:AppsFolder\\" + aumid, IntPtr.Zero, out pidl, 0, out _);
            if (hr == 0 && pidl != IntPtr.Zero)
            {
                var info = new NativeMethods.SHFILEINFO();
                uint size = (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>();
                IntPtr result = NativeMethods.SHGetFileInfoPidl(
                    pidl, 0, ref info, size,
                    NativeMethods.SHGFI_PIDL | NativeMethods.SHGFI_DISPLAYNAME | NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);

                if (result != IntPtr.Zero)
                {
                    name = (info.szDisplayName ?? string.Empty).Trim();
                }

                if (info.hIcon != IntPtr.Zero)
                {
                    icon = IconFromHIcon(info.hIcon);
                    NativeMethods.DestroyIcon(info.hIcon);
                }
            }
        }
        catch
        {
            // ignored: caller falls back to the executable or a placeholder
        }
        finally
        {
            if (pidl != IntPtr.Zero) NativeMethods.CoTaskMemFree(pidl);
        }

        var resolved = (name, icon);
        if (name.Length > 0) _shellAppCache[aumid] = resolved;
        return resolved;
    }

    private static ImageSource? LoadShellIconFromPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        var info = new NativeMethods.SHFILEINFO();
        uint size = (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>();
        IntPtr result = NativeMethods.SHGetFileInfoW(
            path, 0, ref info, size,
            NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);

        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;

        var icon = IconFromHIcon(info.hIcon);
        NativeMethods.DestroyIcon(info.hIcon);
        return icon;
    }

    private static ImageSource? IconFromHIcon(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero) return null;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }

    private ImageSource? GetFallbackIcon()
    {
        if (_fallbackIcon != null) return _fallbackIcon;
        try
        {
            string? processPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(processPath))
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(processPath);
                if (icon != null)
                {
                    _fallbackIcon = IconFromHIcon(icon.Handle);
                }
            }
        }
        catch
        {
            // ignored
        }

        if (_fallbackIcon == null)
        {
            try
            {
                _fallbackIcon = IconFromHIcon(System.Drawing.SystemIcons.Application.Handle);
            }
            catch
            {
                // ignored
            }
        }

        return _fallbackIcon;
    }

    // ── Win32 helpers ───────────────────────────────────────────────────────────

    private static string GetProcessImagePath(uint pid)
    {
        IntPtr process = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == IntPtr.Zero) return string.Empty;
        try
        {
            var buffer = new char[2048];
            uint capacity = (uint)buffer.Length;
            if (!NativeMethods.QueryFullProcessImageNameW(process, 0, buffer, ref capacity)) return string.Empty;
            return new string(buffer, 0, (int)capacity);
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    private static string? TryGetAppUserModelId(IntPtr hwnd)
    {
        try
        {
            Guid iid = IidPropertyStore;
            int hr = NativeMethods.SHGetPropertyStoreForWindow(hwnd, ref iid, out var store);
            if (hr != 0 || store == null) return null;
            try
            {
                var key = new NativeMethods.PROPERTYKEY
                {
                    fmtid = PKeyAppUserModelIdFmtid,
                    pid = PKeyAppUserModelIdPid,
                };
                store.GetValue(ref key, out NativeMethods.PROPVARIANT value);
                try
                {
                    // VT_LPWSTR = 31, VT_BSTR = 8
                    if (value.vt == 31 && value.p1 != IntPtr.Zero)
                    {
                        return Marshal.PtrToStringUni(value.p1);
                    }

                    if (value.vt == 8 && value.p1 != IntPtr.Zero)
                    {
                        return Marshal.PtrToStringBSTR(value.p1);
                    }

                    return null;
                }
                finally
                {
                    NativeMethods.PropVariantClear(ref value);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }
        catch
        {
            return null;
        }
    }

    private static uint FindHostedAppProcessId(IntPtr frameHwnd, uint frameProcessId)
    {
        uint corePid = 0;
        uint otherPid = 0;

        NativeMethods.EnumChildWindows(frameHwnd, (child, _) =>
        {
            NativeMethods.GetWindowThreadProcessId(child, out uint childPid);
            if (childPid == 0 || childPid == frameProcessId) return true;

            string className = WindowEnumerator.GetClassName(child);
            if (className.Equals("Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase))
            {
                corePid = childPid;
                return false;
            }

            if (otherPid == 0) otherPid = childPid;
            return true;
        }, IntPtr.Zero);

        return corePid != 0 ? corePid : otherPid;
    }
}
