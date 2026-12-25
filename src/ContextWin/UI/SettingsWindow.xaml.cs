using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.UI;

/// <summary>Small modal dialog for capturing the two global hotkeys.</summary>
public partial class SettingsWindow : Window
{
    private readonly Func<HotkeyGesture, HotkeyGesture, string?> _apply;
    private HotkeyGesture _allWindows;
    private HotkeyGesture _sameApp;

    public SettingsWindow(
        HotkeyGesture allWindows,
        HotkeyGesture sameApp,
        Func<HotkeyGesture, HotkeyGesture, string?> apply)
    {
        InitializeComponent();
        _apply = apply;
        _allWindows = allWindows;
        _sameApp = sameApp;

        AllHotkeyBox.Text = allWindows.Display;
        SameAppHotkeyBox.Text = sameApp.Display;

        SourceInitialized += (_, _) =>
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int dark = 1;
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            }
            catch
            {
                // dark title bar is cosmetic only
            }
        };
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
        _allWindows = HotkeyGesture.DefaultAllWindows;
        _sameApp = HotkeyGesture.DefaultSameApp;
        AllHotkeyBox.Text = _allWindows.Display;
        SameAppHotkeyBox.Text = _sameApp.Display;
        HideError();
    }

    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
        if (_allWindows == _sameApp)
        {
            ShowError("两个模式的热键不能相同，请修改其中一个。");
            return;
        }

        string? error = _apply(_allWindows, _sameApp);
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
