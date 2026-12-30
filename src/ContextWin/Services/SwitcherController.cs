using System.Windows.Threading;
using ContextWin.Interop;
using ContextWin.Models;

namespace ContextWin.Services;

/// <summary>
/// Orchestrates the two switching modes: snapshot on first hotkey press, advance on repeated
/// presses, commit when the modifiers are released, cancel on Escape.
/// All external effects (keys, overlay, activation) go through small seams so the state
/// machine can be exercised headlessly by ContextWin.IntegrationTest.
/// </summary>
public sealed class SwitcherController : IDisposable
{
    private readonly IHotkeySource _hotkeys;
    private readonly IWindowEnumerator _enumerator;
    private readonly IWindowTracker _tracker;
    private readonly IAppInfoResolver _appInfo;
    private readonly ISwitcherOverlay _overlay;
    private readonly Func<int, bool> _isKeyDown;
    private readonly Func<IntPtr> _getForeground;
    private readonly Action<IntPtr> _activate;
    private readonly Func<IntPtr, bool> _isStillValid;
    private readonly DispatcherTimer _timer;

    private SwitchMode? _activeMode;
    private uint _activeModifiers;
    private List<SwitchItem> _items = new();
    private int _selectedIndex;
    private bool _escWasDown;

    private bool _suppressUntilReleased;
    private uint _suppressModifiers;
    private bool _disposed;

    public SwitcherController(
        IHotkeySource hotkeys,
        IWindowEnumerator enumerator,
        IWindowTracker tracker,
        IAppInfoResolver appInfo,
        ISwitcherOverlay overlay,
        Func<int, bool>? isKeyDown = null,
        Func<IntPtr>? getForeground = null,
        Action<IntPtr>? activate = null,
        Func<IntPtr, bool>? isStillValid = null)
    {
        _hotkeys = hotkeys;
        _enumerator = enumerator;
        _tracker = tracker;
        _appInfo = appInfo;
        _overlay = overlay;

        _isKeyDown = isKeyDown ?? KeyState.IsKeyDown;
        _getForeground = getForeground ?? NativeMethods.GetForegroundWindow;
        _activate = activate ?? (h => ForegroundActivator.Activate(h));
        _isStillValid = isStillValid ?? (h => NativeMethods.IsWindow(h) && NativeMethods.IsWindowVisible(h));

        _hotkeys.Pressed += OnHotkeyPressed;
        _hotkeys.CancelRequested += CancelActive;
        _overlay.ItemPicked += OnItemPicked;
        _overlay.CancelRequested += OnCancelRequested;

        _timer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _timer.Tick += OnTimerTick;
    }

    private bool ModifiersHeld(uint modifiers) => KeyState.AreModifiersHeld(modifiers, _isKeyDown);

    private void OnHotkeyPressed(SwitchMode mode, uint? systemModifiers = null)
    {
        if (_disposed) return;
        if (_suppressUntilReleased) return;

        if (_activeMode is { } active)
        {
            if (active == mode)
            {
                Advance();
            }
            // The other mode's hotkey is ignored while the panel is open.
            return;
        }

        Open(mode, systemModifiers);
    }

    private void Open(SwitchMode mode, uint? systemModifiers)
    {
        if ((systemModifiers ?? _hotkeys.GestureFor(mode)?.Modifiers) is not uint modifiers) return;

        // Make sure the MRU head is the current foreground window before snapshotting.
        _tracker.ObserveForeground();
        IntPtr foreground = _getForeground();

        List<WindowInfo> windows = _enumerator.Enumerate();
        List<WindowInfo> ordered = _tracker.Order(windows);

        var resolved = new List<(WindowInfo Window, AppInfo App)>(ordered.Count);
        foreach (var window in ordered)
        {
            resolved.Add((window, _appInfo.Resolve(window)));
        }

        List<SwitchItem> items;
        if (mode == SwitchMode.AllWindows)
        {
            items = resolved.Select(x => SwitchItem.From(x.Window, x.App)).ToList();
        }
        else
        {
            if (foreground == IntPtr.Zero) return;

            AppInfo? foregroundApp = resolved.FirstOrDefault(x => x.Window.Handle == foreground).App;
            if (foregroundApp == null)
            {
                NativeMethods.GetWindowThreadProcessId(foreground, out uint fgPid);
                if (fgPid == 0) return;
                foregroundApp = _appInfo.Resolve(new WindowInfo
                {
                    Handle = foreground,
                    ProcessId = fgPid,
                    Title = string.Empty,
                    ClassName = string.Empty,
                });
            }

            items = resolved
                .Where(x => x.App.Identity == foregroundApp.Identity)
                .Select(x => SwitchItem.From(x.Window, x.App))
                .ToList();
        }

        // One entry means there is nothing to switch to: do not show the panel.
        if (items.Count <= 1) return;

        int currentIndex = items.FindIndex(i => i.Handle == foreground);
        int selectedIndex = currentIndex >= 0 ? (currentIndex + 1) % items.Count : 0;

        _activeMode = mode;
        _activeModifiers = modifiers;
        _items = items;
        _selectedIndex = selectedIndex;
        _escWasDown = _isKeyDown(NativeMethods.VK_ESCAPE);
        _suppressUntilReleased = false;

        // If the modifiers were already released before WM_HOTKEY reached us (a very quick
        // tap), commit immediately without flashing the panel.
        if (!ModifiersHeld(modifiers))
        {
            CommitCore();
            return;
        }

        var size = _overlay.ComputePanelSize(items.Count);
        _overlay.Present(items, selectedIndex, size.WidthDip, size.HeightDip);
        _timer.Start();
    }

    private void Advance()
    {
        if (_activeMode is null || _items.Count == 0) return;
        _selectedIndex = (_selectedIndex + 1) % _items.Count;
        _overlay.SelectIndex(_selectedIndex);
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_activeMode is not null)
        {
            bool escDown = _isKeyDown(NativeMethods.VK_ESCAPE);
            if (escDown && !_escWasDown)
            {
                _escWasDown = true;
                CancelActive();
                return;
            }

            _escWasDown = escDown;

            if (!ModifiersHeld(_activeModifiers))
            {
                CommitCore();
                _timer.Stop();
                return;
            }

            return;
        }

        if (_suppressUntilReleased)
        {
            if (!ModifiersHeld(_suppressModifiers))
            {
                _suppressUntilReleased = false;
                _timer.Stop();
            }

            return;
        }

        _timer.Stop();
    }

    private void CommitCore()
    {
        if (_activeMode is null) return;

        int count = _items.Count;
        int start = _selectedIndex;
        var items = _items;
        _activeMode = null;
        _items = new List<SwitchItem>();
        _selectedIndex = 0;

        _overlay.HidePanel();
        _timer.Stop();

        // Skip entries that disappeared while the panel was open; activate the next valid one.
        for (int offset = 0; offset < count; offset++)
        {
            SwitchItem candidate = items[(start + offset) % count];
            if (!_isStillValid(candidate.Handle))
            {
                continue;
            }

            _tracker.Promote(candidate.Handle);
            _activate(candidate.Handle);
            break;
        }
    }

    private void CancelActive()
    {
        if (_activeMode is null) return;

        uint modifiers = _activeModifiers;
        _activeMode = null;
        _items = new List<SwitchItem>();
        _selectedIndex = 0;

        _overlay.HidePanel();

        // Swallow further presses of the chord until its modifiers are released; otherwise
        // a repeat press while still holding them would immediately reopen the panel.
        _suppressUntilReleased = true;
        _suppressModifiers = modifiers;
        if (!ModifiersHeld(modifiers))
        {
            _suppressUntilReleased = false;
            _timer.Stop();
        }
    }

    private void OnCancelRequested()
    {
        CancelActive();
    }

    private void OnItemPicked(int index)
    {
        if (_activeMode is null) return;
        if (index < 0 || index >= _items.Count) return;

        _selectedIndex = index;
        uint modifiers = _activeModifiers;
        CommitCore();

        if (ModifiersHeld(modifiers))
        {
            _suppressUntilReleased = true;
            _suppressModifiers = modifiers;
            _timer.Start();
        }
    }

    // Test seams (see InternalsVisibleTo in ContextWin.csproj).
    internal void SimulateHotkey(SwitchMode mode) => OnHotkeyPressed(mode);
    internal void SimulateTimerTick() => OnTimerTick(null, EventArgs.Empty);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _hotkeys.Pressed -= OnHotkeyPressed;
        _hotkeys.CancelRequested -= CancelActive;
        _overlay.ItemPicked -= OnItemPicked;
        _overlay.CancelRequested -= OnCancelRequested;
    }
}
