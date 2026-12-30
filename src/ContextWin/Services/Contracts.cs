using ContextWin.Models;

namespace ContextWin.Services;

/// <summary>Source of global hotkey presses and the gestures currently registered.</summary>
public interface IHotkeySource
{
    event Action<SwitchMode, uint?>? Pressed;
    event Action? CancelRequested;
    HotkeyGesture? GestureFor(SwitchMode mode);
}

/// <summary>Provider of the switchable window snapshot.</summary>
public interface IWindowEnumerator
{
    List<WindowInfo> Enumerate();
}

/// <summary>Maintains MRU order of top-level windows.</summary>
public interface IWindowTracker : IDisposable
{
    void ObserveForeground();
    void Promote(IntPtr hwnd);
    List<WindowInfo> Order(IReadOnlyList<WindowInfo> windows);
}

/// <summary>Resolves program identity, display name and icon for a window.</summary>
public interface IAppInfoResolver
{
    AppInfo Resolve(WindowInfo window);
}

/// <summary>Abstraction of the switcher panel so the controller can be tested headlessly.</summary>
public interface ISwitcherOverlay
{
    event Action<int>? ItemPicked;
    event Action? CancelRequested;

    (double WidthDip, double HeightDip) ComputePanelSize(int itemCount);
    void Present(IReadOnlyList<SwitchItem> items, int selectedIndex, double widthDip, double heightDip);
    void SelectIndex(int index);
    void HidePanel();
}
