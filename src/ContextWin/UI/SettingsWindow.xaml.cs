using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ContextWin.Interop;
using ContextWin.Models;
using ContextWin.Services;

namespace ContextWin.UI;

/// <summary>Modal dialog for theme, global hotkeys and auto-start.</summary>
public partial class SettingsWindow : Window
{
    private readonly Func<HotkeyGesture, HotkeyGesture, ThemePreference, bool, SystemShortcuts, string?> _apply;
    private HotkeyGesture _allWindows;
    private HotkeyGesture _sameApp;
    private ThemePreference _themePreference;
    private bool _loading;
    private IntPtr _hwnd;

    public SettingsWindow(
        HotkeyGesture allWindows,
        HotkeyGesture sameApp,
        ThemePreference themePreference,
        bool autoStart,
        SystemShortcuts shortcuts,
        Func<HotkeyGesture, HotkeyGesture, ThemePreference, bool, SystemShortcuts, string?> apply)
    {
        InitializeComponent();
        _apply = apply;
        _allWindows = allWindows;
        _sameApp = sameApp;
        _themePreference = themePreference;

        AllHotkeyBox.Text = allWindows.Display;
        SameAppHotkeyBox.Text = sameApp.Display;

        _loading = true;
        switch (themePreference)
        {
            case ThemePreference.Light:
                ThemeLightRadio.IsChecked = true;
                break;
            case ThemePreference.Dark:
                ThemeDarkRadio.IsChecked = true;
                break;
            default:
                ThemeSystemRadio.IsChecked = true;
                break;
        }

        AutoStartCheck.IsChecked = autoStart;
        AltTabCheck.IsChecked = shortcuts.AltTab;
        WinTabCheck.IsChecked = shortcuts.WinTab;
        BlockWinStartCheck.IsChecked = shortcuts.BlockWinStart;
        _loading = false;

        // Apply the visual palette before the window is shown so it never flashes the wrong theme.
        ApplyVisualTheme(ThemeManager.Resolve(_themePreference));

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyTitleBarTheme(ThemeManager.Resolve(_themePreference));
        };
    }

    private void ThemeSegment_OnChecked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        if (ReferenceEquals(sender, ThemeLightRadio))
        {
            _themePreference = ThemePreference.Light;
        }
        else if (ReferenceEquals(sender, ThemeDarkRadio))
        {
            _themePreference = ThemePreference.Dark;
        }
        else
        {
            _themePreference = ThemePreference.System;
        }

        // Live preview inside the dialog; the choice is saved only when the user clicks 保存.
        ApplyVisualTheme(ThemeManager.Resolve(_themePreference));
    }

    private void ApplyVisualTheme(AppTheme theme)
    {
        ThemeManager.ApplySettingsResources(Resources, theme);
        ApplyTitleBarTheme(theme);
    }

    private void ApplyTitleBarTheme(AppTheme theme)
    {
        if (_hwnd == IntPtr.Zero) return;
        try
        {
            int dark = theme == AppTheme.Dark ? 1 : 0;
            NativeMethods.DwmSetWindowAttribute(
                _hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch
        {
            // title bar theming is cosmetic only
        }
    }

    private void HotkeyBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box) return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (IsModifierKey(key))
        {
            e.Handled = true;
            return;
        }

        ModifierKeys wpfModifiers = Keyboard.Modifiers;
        uint modifiers = (uint)(wpfModifiers & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Windows));

        if (modifiers == 0)
        {
            // Keep normal dialog keyboard behaviour for Escape (cancel) and Tab (move focus).
            if (key is Key.Escape or Key.Tab) return;
            ShowError("热键至少需要一个修饰键（Ctrl / Shift / Alt / Win），请按住修饰键再按普通按键。");
            e.Handled = true;
            return;
        }

        int virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey <= 0 || !HotkeyGesture.IsSupportedKey((uint)virtualKey))
        {
            ShowError($"不支持按键「{key}」，请换一个组合。");
            e.Handled = true;
            return;
        }

        var gesture = new HotkeyGesture(modifiers, (uint)virtualKey);
        if (ReferenceEquals(box, AllHotkeyBox))
        {
            _allWindows = gesture;
        }
        else
        {
            _sameApp = gesture;
        }

        box.Text = gesture.Display;
        box.CaretIndex = box.Text.Length;
        HideError();
        e.Handled = true;
    }

    private static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or
        Key.LWin or Key.RWin or
        Key.ImeProcessed or Key.DeadCharProcessed or Key.None;

    private void Reset_OnClick(object sender, RoutedEventArgs e)
    {
        // Reset every option in the dialog to its default; nothing is saved until 保存.
        _allWindows = HotkeyGesture.DefaultAllWindows;
        _sameApp = HotkeyGesture.DefaultSameApp;
        AllHotkeyBox.Text = _allWindows.Display;
        SameAppHotkeyBox.Text = _sameApp.Display;

        _themePreference = ThemePreference.System;
        _loading = true;
        ThemeSystemRadio.IsChecked = true;
        _loading = false;
        AutoStartCheck.IsChecked = true;
        AltTabCheck.IsChecked = WinTabCheck.IsChecked = BlockWinStartCheck.IsChecked = false;
        ApplyVisualTheme(ThemeManager.Resolve(_themePreference));

        HideError();
    }

    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
        if (_allWindows == _sameApp)
        {
            ShowError("两个模式的热键不能相同，请修改其中一个。");
            return;
        }

        ThemePreference theme = ThemeDarkRadio.IsChecked == true
            ? ThemePreference.Dark
            : ThemeLightRadio.IsChecked == true
                ? ThemePreference.Light
                : ThemePreference.System;
        bool autoStart = AutoStartCheck.IsChecked == true;

        string? error = _apply(_allWindows, _sameApp, theme, autoStart,
            new SystemShortcuts(AltTabCheck.IsChecked == true, WinTabCheck.IsChecked == true,
                BlockWinStartCheck.IsChecked == true));
        if (error != null)
        {
            ShowError(error);
            return;
        }

        DialogResult = true;
    }

    private void Cancel_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void HideError()
    {
        ErrorText.Text = string.Empty;
        ErrorText.Visibility = Visibility.Collapsed;
    }
}
