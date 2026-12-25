using Microsoft.Win32;

namespace ContextWin.Services;

/// <summary>
/// Manages the per-user "start with Windows" entry under HKCU\...\Run.
/// The app is elevated when it runs, so writing its own user hive entry needs no extra privileges.
/// </summary>
public static class AutoStartService
{
    internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ValueName = "ContextWin";

    /// <summary>Enables or disables auto-start for the current executable.</summary>
    public static bool TrySet(bool enabled, out string? error) =>
        TrySet(enabled, RunKeyPath, ValueName, out error);

    /// <summary>Testable overload that can write to an arbitrary HKCU subkey.</summary>
    internal static bool TrySet(bool enabled, string subKeyPath, string valueName, out string? error)
    {
        error = null;
        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(subKeyPath, writable: true);
            if (key == null)
            {
                error = "无法打开开机自启的注册表项。";
                return false;
            }

            if (enabled)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    error = "无法确定当前程序路径，不能设置开机自启。";
                    return false;
                }

                string command = "\"" + exePath + "\"";
                key.SetValue(valueName, command, RegistryValueKind.String);
                if (!string.Equals(key.GetValue(valueName) as string, command, StringComparison.Ordinal))
                {
                    error = "写入开机自启注册表项后校验失败。";
                    return false;
                }
            }
            else
            {
                key.DeleteValue(valueName, throwOnMissingValue: false);
                if (key.GetValue(valueName) != null)
                {
                    error = "删除开机自启注册表项失败。";
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            error = "无法更新开机自启设置：" + ex.Message;
            return false;
        }
    }
}
