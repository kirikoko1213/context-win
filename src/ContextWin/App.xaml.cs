using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using ContextWin.Models;
using ContextWin.Services;
using ContextWin.UI;

namespace ContextWin;

public partial class App : Application
{
    private Mutex? _mutex;
    private bool _ownsMutex;
    private SettingsStore? _settingsStore;
    private AppSettings _settings = new();
    private HotkeyService? _hotkeys;
    private WindowTracker? _tracker;
    private SwitcherController? _controller;
    private OverlayWindow? _overlay;
    private TrayIconService? _tray;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The exe manifest requests requireAdministrator, so Windows refuses to start the
        // process at all when the user declines the UAC prompt. This runtime check is a
        // second line of defense (e.g. if the manifest were ever not honoured).
        bool isAdministrator;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
        {
            isAdministrator = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        if (!isAdministrator)
        {
            MessageBox.Show("ContextWin 需要以管理员身份运行，用户未授予管理员权限时无法使用。", "ContextWin",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown();
            return;
        }

        _mutex = new Mutex(true, @"Local\ContextWin.SingleInstance", out bool createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            MessageBox.Show("ContextWin 已经在运行，请在系统托盘中查看。", "ContextWin",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ContextWin");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "error.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {args.Exception}\r\n");
            }
            catch
            {
                // logging is best-effort
            }

            MessageBox.Show("ContextWin 发生未预期的错误：\n" + args.Exception.Message, "ContextWin",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        _settingsStore = new SettingsStore();
        _settings = _settingsStore.Load();

        // Auto-start is on by default. On every startup the Run entry is kept in sync with
        // the saved preference and with this executable's current path.
        string? autoStartError = null;
        if (!AutoStartService.TrySet(_settings.AutoStart, out string? autoStartMessage))
        {
            autoStartError = autoStartMessage;
        }

        HotkeyGesture all = HotkeyGesture.Parse(_settings.AllWindowsHotkey) ?? HotkeyGesture.DefaultAllWindows;
        HotkeyGesture same = HotkeyGesture.Parse(_settings.SameAppHotkey) ?? HotkeyGesture.DefaultSameApp;

        _hotkeys = new HotkeyService();
        string? startupError = null;
        if (!_hotkeys.TrySetHotkeys(all, same, out string? error))
        {
            startupError = error ?? "无法注册热键。";
            if (_hotkeys.TrySetHotkeys(HotkeyGesture.DefaultAllWindows, HotkeyGesture.DefaultSameApp, out string? fallbackError))
            {
                startupError += "\n已临时恢复默认热键，可在设置中修改。";
            }
            else
            {
                startupError += "\n默认热键也无法注册：" + (fallbackError ?? "未知错误");
            }
        }

        if (!_hotkeys.TrySetShortcuts(new(_settings.CaptureAltTab, _settings.CaptureWinTab, _settings.BlockWinStart), out string? hookError))
        {
            startupError = startupError == null ? hookError : startupError + "\n" + hookError;
        }

        _tracker = new WindowTracker();
        _overlay = new OverlayWindow { ThemePreference = ThemeManager.ParsePreference(_settings.Theme) };
        _controller = new SwitcherController(_hotkeys, new WindowEnumerator(), _tracker, new AppInfoResolver(), _overlay);

        _tray = new TrayIconService(ShowSettings, Shutdown);

        if (startupError != null)
        {
            _tray.ShowBalloon("ContextWin 热键注册失败", Truncate(startupError, 240));
        }
        else if (autoStartError != null)
        {
            _tray.ShowBalloon("ContextWin 开机自启设置失败", Truncate(autoStartError, 240));
        }
        else
        {
            HotkeyGesture registeredAll = _hotkeys.AllWindowsGesture ?? HotkeyGesture.DefaultAllWindows;
            HotkeyGesture registeredSame = _hotkeys.SameAppGesture ?? HotkeyGesture.DefaultSameApp;
            _tray.ShowBalloon("ContextWin 已启动",
                $"{registeredAll.Display}：所有窗口  ·  {registeredSame.Display}：同程序窗口\n按住修饰键连点热键循环，松开确认；Esc 取消。右键托盘图标可设置。");
        }
    }

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength] + "…";

    private void ShowSettings()
    {
        if (_hotkeys is null) return;

        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            _settingsWindow.Activate();
            return;
        }

        HotkeyGesture all = _hotkeys.AllWindowsGesture
            ?? HotkeyGesture.Parse(_settings.AllWindowsHotkey)
            ?? HotkeyGesture.DefaultAllWindows;
        HotkeyGesture same = _hotkeys.SameAppGesture
            ?? HotkeyGesture.Parse(_settings.SameAppHotkey)
            ?? HotkeyGesture.DefaultSameApp;

        var window = new SettingsWindow(
            all,
            same,
            ThemeManager.ParsePreference(_settings.Theme),
            _settings.AutoStart,
            _hotkeys.Shortcuts,
            TryApplySettings);
        _settingsWindow = window;
        try
        {
            window.ShowDialog();
        }
        finally
        {
            _settingsWindow = null;
        }
    }

    private string? TryApplySettings(HotkeyGesture all, HotkeyGesture same, ThemePreference theme, bool autoStart, SystemShortcuts shortcuts)
    {
        if (_hotkeys is null) return "内部错误：热键服务不可用。";

        bool autoStartChanged = autoStart != _settings.AutoStart;
        if (autoStartChanged && !AutoStartService.TrySet(autoStart, out string? autoStartError))
        {
            return autoStartError ?? "无法更新开机自启设置。";
        }

        SystemShortcuts previous = _hotkeys.Shortcuts;
        if (!_hotkeys.TrySetShortcuts(shortcuts, out string? error) ||
            !_hotkeys.TrySetHotkeys(all, same, out error))
        {
            _hotkeys.TrySetShortcuts(previous, out _);
            // Roll back the registry change so it stays consistent with the saved settings.
            if (autoStartChanged)
            {
                AutoStartService.TrySet(_settings.AutoStart, out _);
            }

            return error ?? "无法注册热键。";
        }

        _settings.CaptureAltTab = shortcuts.AltTab;
        _settings.CaptureWinTab = shortcuts.WinTab;
        _settings.BlockWinStart = shortcuts.BlockWinStart;
        _settings.AllWindowsHotkey = all.Display;
        _settings.SameAppHotkey = same.Display;
        _settings.Theme = ThemeManager.ToStorageValue(theme);
        _settings.AutoStart = autoStart;
        if (_overlay != null)
        {
            _overlay.ThemePreference = theme;
        }

        if (_settingsStore?.Save(_settings) == false)
        {
            return "设置已生效，但写入设置文件失败，请检查磁盘权限。";
        }

        return null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        _controller = null;

        if (_overlay != null)
        {
            try
            {
                _overlay.Close();
            }
            catch
            {
                // ignored
            }

            _overlay = null;
        }

        _hotkeys?.Dispose();
        _hotkeys = null;

        _tracker?.Dispose();
        _tracker = null;

        _tray?.Dispose();
        _tray = null;

        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch
            {
                // ignored
            }
        }

        _mutex?.Dispose();
        _mutex = null;

        base.OnExit(e);
    }
}
