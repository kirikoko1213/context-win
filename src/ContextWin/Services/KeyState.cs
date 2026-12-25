using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.Services;

/// <summary>
/// Polling helpers for modifier keys and Escape. Used only while the switcher panel is open
/// (RegisterHotKey reports key-down only, so key-up has to be observed this way).
/// </summary>
public static class KeyState
{
    public static bool IsKeyDown(int virtualKey) =>
        (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static bool IsDownPair(Func<int, bool> isKeyDown, int left, int right) =>
        isKeyDown(left) || isKeyDown(right);

    /// <summary>True when every modifier required by <paramref name="modifiers"/> is currently held.</summary>
    public static bool AreModifiersHeld(uint modifiers) => AreModifiersHeld(modifiers, IsKeyDown);

    /// <summary>Testable overload: evaluates the modifier state through <paramref name="isKeyDown"/>.</summary>
    public static bool AreModifiersHeld(uint modifiers, Func<int, bool> isKeyDown)
    {
        if ((modifiers & HotkeyGesture.ModControl) != 0
            && !IsDownPair(isKeyDown, NativeMethods.VK_LCONTROL, NativeMethods.VK_RCONTROL))
            return false;
        if ((modifiers & HotkeyGesture.ModShift) != 0
            && !IsDownPair(isKeyDown, NativeMethods.VK_LSHIFT, NativeMethods.VK_RSHIFT))
            return false;
        if ((modifiers & HotkeyGesture.ModAlt) != 0
            && !IsDownPair(isKeyDown, NativeMethods.VK_LMENU, NativeMethods.VK_RMENU))
            return false;
        if ((modifiers & HotkeyGesture.ModWin) != 0
            && !IsDownPair(isKeyDown, NativeMethods.VK_LWIN, NativeMethods.VK_RWIN))
            return false;
        return true;
    }
}
