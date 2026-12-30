using ContextWin.Interop;
using ContextWin.Models;
using ContextWin.Services;

namespace ContextWin.IntegrationTest;

/// <summary>
/// Headless state-machine tests for SwitcherController. Real key state, overlay rendering and
/// window activation are replaced with fakes; the real overlay UI is covered separately by
/// ContextWin.UiPreview.
/// </summary>
internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition)
        {
            _passed++;
        }
        else
        {
            _failed++;
            Console.WriteLine("FAIL: " + name);
        }
    }

    private static void Eq<T>(T actual, T expected, string name)
    {
        Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{name}: expected <{expected}>, got <{actual}>");
    }

    private static int Main()
    {
        SystemShortcutCycle();
        BasicCycleAndCommit();
        SameAppMode();
        OtherHotkeyIgnoredWhileOpen();
        EscapeCancelsAndSuppressesUntilRelease();
        QuickTapCommitsImmediately();
        SingleWindowIsNoOp();
        InvalidTargetsAreSkipped();
        ClickPicksAndSuppressesUntilRelease();
        MissingGestureIsIgnored();
        SameAppSingleWindowShowsPanel();
        ReleasingEitherSameAppModifierCommits();
        MissingForegroundBehaviour();
        MruUpdatesAfterCommit();

        Console.WriteLine($"IntegrationTest: {_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }

    // ── Scenarios ───────────────────────────────────────────────────────────────

    private const uint PidX = 1001;
    private const uint PidY = 2002;

    private static readonly IntPtr H1 = new(101);
    private static readonly IntPtr H2 = new(102);
    private static readonly IntPtr H3 = new(103);
    private static readonly IntPtr H4 = new(104);

    /// <summary>
    /// Four windows in MRU order H1, H2, H3, H4. H1/H2/H4 belong to program X, H3 to program Y.
    /// H1 is foreground. Ctrl and Shift are held; Escape is up.
    /// </summary>
    private static Scene NewScene()
    {
        var scene = new Scene();
        scene.AddWindow(H1, "X one", PidX, "app:x", "XApp");
        scene.AddWindow(H2, "X two", PidX, "app:x", "XApp");
        scene.AddWindow(H3, "Y only", PidY, "app:y", "YApp");
        scene.AddWindow(H4, "X three", PidX, "app:x", "XApp");
        scene.Tracker.Mru.AddRange(new[] { H1, H2, H3, H4 });
        scene.Foreground = H1;
        scene.SetKey(NativeMethods.VK_LCONTROL, true);
        scene.SetKey(NativeMethods.VK_LSHIFT, true);
        scene.SetKey(NativeMethods.VK_ESCAPE, false);
        scene.Valid.UnionWith(new[] { H1, H2, H3, H4 });
        return scene;
    }

    private static IntPtr[] Handles(IReadOnlyList<SwitchItem> items) => items.Select(i => i.Handle).ToArray();

    private static bool Same(IntPtr[] a, params IntPtr[] b) => a.SequenceEqual(b);

    private static void SystemShortcutCycle()
    {
        foreach (var (mode, modifier, key, count) in new[]
        {
            (SwitchMode.AllWindows, HotkeyGesture.ModAlt, NativeMethods.VK_LMENU, 4),
            (SwitchMode.SameApp, HotkeyGesture.ModWin, NativeMethods.VK_RWIN, 3)
        })
        {
            var s = NewScene();
            s.SetKey(NativeMethods.VK_LCONTROL, false);
            s.SetKey(NativeMethods.VK_LSHIFT, false);
            s.SetKey(key, true);
            s.Hotkeys.Press(mode, modifier);
            s.Tick();
            Check(s.Overlay.Visible && s.Overlay.Items.Count == count, $"{mode} held");
            s.Hotkeys.Press(mode, modifier);
            Eq(s.Overlay.SelectedIndex, 2, $"{mode} repeated Tab");
            s.Hotkeys.Cancel();
            s.Hotkeys.Press(mode, modifier);
            Check(!s.Overlay.Visible && s.Activated.Count == 0, $"{mode} Esc suppresses repeat");
            s.SetKey(key, false);
            s.Tick();
            s.SetKey(key, true);
            s.Hotkeys.Press(mode, modifier);
            s.SetKey(key, false);
            s.Tick();
            Check(s.Activated.SequenceEqual(new[] { H2 }), $"{mode} release commits");
        }
    }

    private static void BasicCycleAndCommit()
    {
        var s = NewScene();
        s.Press(SwitchMode.AllWindows);

        Check(s.Overlay.Visible, "A: panel opens");
        Eq(s.Overlay.Items.Count, 4, "A: lists every window");
        Check(Same(Handles(s.Overlay.Items), H1, H2, H3, H4), "A: MRU order with current first");
        Eq(s.Overlay.SelectedIndex, 1, "A: initial highlight is second row");

        s.Press(SwitchMode.AllWindows);
        Eq(s.Overlay.SelectedIndex, 2, "A: second press -> row 2");
        s.Press(SwitchMode.AllWindows);
        Eq(s.Overlay.SelectedIndex, 3, "A: third press -> row 3");
        s.Press(SwitchMode.AllWindows);
        Eq(s.Overlay.SelectedIndex, 0, "A: fourth press wraps to row 0");
        s.Press(SwitchMode.AllWindows);
        Eq(s.Overlay.SelectedIndex, 1, "A: fifth press -> row 1");
        Eq(s.Overlay.PresentCount, 1, "A: overlay presented only once per hold");
        Check(s.Activated.Count == 0, "A: nothing activated while holding");

        // Still holding Ctrl: ticking must not commit.
        s.Tick();
        Check(s.Overlay.Visible && s.Activated.Count == 0, "A: still open while Ctrl held");

        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick();
        Check(!s.Overlay.Visible, "A: closed after releasing Ctrl");
        Check(s.Activated.SequenceEqual(new[] { H2 }), "A: activated highlighted window H2");
        Check(s.Tracker.Promotions.Count > 0 && s.Tracker.Promotions[^1] == H2, "A: highlighted window promoted in MRU");
        Check(s.Tracker.ObservedCount > 0, "A: foreground observed before snapshot");
    }

    private static void SameAppMode()
    {
        var s = NewScene();
        s.Press(SwitchMode.SameApp);

        Check(s.Overlay.Visible, "B: panel opens");
        Check(Same(Handles(s.Overlay.Items), H1, H2, H4), "B: only windows of the foreground program (MRU order)");
        Eq(s.Overlay.SelectedIndex, 1, "B: initial highlight is second row");
        s.Press(SwitchMode.SameApp);
        Eq(s.Overlay.SelectedIndex, 2, "B: second press -> row 2 (H4)");
        s.Press(SwitchMode.SameApp);
        Eq(s.Overlay.SelectedIndex, 0, "B: wraps to row 0");

        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.SetKey(NativeMethods.VK_LSHIFT, false);
        s.Tick();
        Check(!s.Overlay.Visible, "B: closed after release");
        Check(s.Activated.SequenceEqual(new[] { H1 }), "B: activated wrapped row H1");
    }

    private static void OtherHotkeyIgnoredWhileOpen()
    {
        var s = NewScene();
        s.Press(SwitchMode.AllWindows);
        s.Press(SwitchMode.AllWindows);
        Eq(s.Overlay.SelectedIndex, 2, "A: advanced to row 2");

        s.Press(SwitchMode.SameApp);
        Eq(s.Overlay.SelectedIndex, 2, "A: other mode's hotkey does not move selection");
        Eq(s.Overlay.Items.Count, 4, "A: other mode's hotkey does not replace the list");
        Eq(s.Overlay.PresentCount, 1, "A: other mode's hotkey does not reopen");

        s.Press(SwitchMode.AllWindows);
        Eq(s.Overlay.SelectedIndex, 3, "A: own hotkey still advances");
    }

    private static void EscapeCancelsAndSuppressesUntilRelease()
    {
        var s = NewScene();
        s.Press(SwitchMode.AllWindows);
        s.SetKey(NativeMethods.VK_ESCAPE, true);
        s.Tick();

        Check(!s.Overlay.Visible, "Esc: panel hidden");
        Check(s.Activated.Count == 0, "Esc: nothing activated");

        // Still holding Ctrl: the chord must not reopen.
        s.Press(SwitchMode.AllWindows);
        Check(!s.Overlay.Visible && s.Overlay.PresentCount == 1, "Esc: suppressed while modifiers held");

        s.SetKey(NativeMethods.VK_ESCAPE, false);
        s.Tick();
        Check(s.Overlay.PresentCount == 1, "Esc: tick after Esc release keeps suppression");

        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick(); // suppression cleared here

        s.SetKey(NativeMethods.VK_LCONTROL, true);
        s.Press(SwitchMode.AllWindows);
        Check(s.Overlay.Visible && s.Overlay.PresentCount == 2, "Esc: opens again after a fresh chord");
        Eq(s.Overlay.SelectedIndex, 1, "Esc: fresh chord restores initial highlight");
    }

    private static void QuickTapCommitsImmediately()
    {
        var s = NewScene();
        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Press(SwitchMode.AllWindows);

        Check(!s.Overlay.Visible, "quick tap: panel does not stay visible");
        Eq(s.Overlay.PresentCount, 0, "quick tap: panel never presented");
        Check(s.Activated.SequenceEqual(new[] { H2 }), "quick tap: commits the second window directly");
    }

    private static void SingleWindowIsNoOp()
    {
        var s = new Scene();
        s.AddWindow(H1, "only", PidX, "app:x", "XApp");
        s.Tracker.Mru.Add(H1);
        s.Foreground = H1;
        s.SetKey(NativeMethods.VK_LCONTROL, true);
        s.Valid.Add(H1);

        s.Press(SwitchMode.AllWindows);
        s.Tick();
        Check(!s.Overlay.Visible && s.Overlay.PresentCount == 0, "single: no panel");
        Check(s.Activated.Count == 0, "single: nothing activated");

        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick();
        Check(s.Activated.Count == 0, "single: release changes nothing");
    }

    private static void InvalidTargetsAreSkipped()
    {
        var s = NewScene();
        s.Press(SwitchMode.AllWindows); // highlights H2
        s.Valid.Remove(H2);
        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick();
        Check(s.Activated.SequenceEqual(new[] { H3 }), "invalid: skips closed window and activates next valid (H3)");

        var s2 = NewScene();
        s2.Press(SwitchMode.AllWindows);
        s2.Valid.Clear();
        s2.SetKey(NativeMethods.VK_LCONTROL, false);
        s2.Tick();
        Check(s2.Activated.Count == 0, "invalid: none valid -> nothing activated");
        Check(!s2.Overlay.Visible, "invalid: panel still closes");
    }

    private static void ClickPicksAndSuppressesUntilRelease()
    {
        var s = NewScene();
        s.Press(SwitchMode.AllWindows);
        s.Overlay.Pick(3);

        Check(!s.Overlay.Visible, "click: panel hidden");
        Check(s.Activated.SequenceEqual(new[] { H4 }), "click: picked row activated immediately");

        // Ctrl is still held by the user; pressing the chord again must not reopen.
        s.Press(SwitchMode.AllWindows);
        Check(!s.Overlay.Visible && s.Overlay.PresentCount == 1, "click: suppressed while modifiers held");

        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick();
        s.SetKey(NativeMethods.VK_LCONTROL, true);
        s.Press(SwitchMode.AllWindows);
        Check(s.Overlay.Visible && s.Overlay.PresentCount == 2, "click: opens again after modifiers released");
    }

    private static void MissingGestureIsIgnored()
    {
        var s = NewScene();
        s.Hotkeys.Gestures.Remove(SwitchMode.AllWindows);
        s.Press(SwitchMode.AllWindows);
        Check(!s.Overlay.Visible && s.Overlay.PresentCount == 0, "no gesture registered -> no panel");
    }

    private static void SameAppSingleWindowShowsPanel()
    {
        var s = new Scene();
        s.AddWindow(H1, "X one", PidX, "app:x", "XApp");
        s.AddWindow(H3, "Y one", PidY, "app:y", "YApp");
        s.Tracker.Mru.AddRange(new[] { H1, H3 });
        s.Foreground = H1;
        s.SetKey(NativeMethods.VK_LCONTROL, true);
        s.SetKey(NativeMethods.VK_LSHIFT, true);
        s.Valid.UnionWith(new[] { H1, H3 });

        s.Press(SwitchMode.SameApp);
        Check(s.Overlay.Visible && Same(Handles(s.Overlay.Items), H1), "B: show only the current app's single window");
        Eq(s.Overlay.SelectedIndex, 0, "B: highlight sole window");
        s.Press(SwitchMode.SameApp);
        Eq(s.Overlay.SelectedIndex, 0, "B: repeated press keeps sole window selected");
        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.SetKey(NativeMethods.VK_LSHIFT, false);
        s.Tick();
        Check(!s.Overlay.Visible && s.Activated.SequenceEqual(new[] { H1 }), "B: release stays on current window");

        s.SetKey(NativeMethods.VK_LWIN, true);
        s.Hotkeys.Press(SwitchMode.SameApp, HotkeyGesture.ModWin);
        Check(s.Overlay.Visible && Same(Handles(s.Overlay.Items), H1), "B: Win+Tab shows sole window");
        s.Hotkeys.Cancel();
        Check(!s.Overlay.Visible && s.Activated.Count == 1, "B: Esc closes without another activation");
    }

    private static void ReleasingEitherSameAppModifierCommits()
    {
        var s = NewScene();
        s.Press(SwitchMode.SameApp);
        s.SetKey(NativeMethods.VK_LSHIFT, false); // Ctrl still held, Shift released
        s.Tick();
        Check(!s.Overlay.Visible, "B: releasing Shift alone closes the panel");
        Check(s.Activated.SequenceEqual(new[] { H2 }), "B: releasing Shift commits highlight H2");

        var s2 = NewScene();
        s2.Press(SwitchMode.SameApp);
        s2.SetKey(NativeMethods.VK_LCONTROL, false); // Shift still held, Ctrl released
        s2.Tick();
        Check(!s2.Overlay.Visible, "B: releasing Ctrl alone closes the panel");
        Check(s2.Activated.SequenceEqual(new[] { H2 }), "B: releasing Ctrl commits highlight H2");
    }

    private static void MissingForegroundBehaviour()
    {
        var s = NewScene();
        s.Foreground = IntPtr.Zero;

        s.Press(SwitchMode.SameApp);
        Check(!s.Overlay.Visible && s.Overlay.PresentCount == 0, "B: no foreground window -> no panel");

        s.Press(SwitchMode.AllWindows);
        Check(s.Overlay.Visible, "A: without a known foreground window still lists all");
        Eq(s.Overlay.SelectedIndex, 0, "A: no current row -> starts at first row");

        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick();
        Check(s.Activated.SequenceEqual(new[] { H1 }), "A: commits first row");
    }

    private static void MruUpdatesAfterCommit()
    {
        var s = NewScene();
        s.Press(SwitchMode.AllWindows);
        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick();
        Check(s.Activated.SequenceEqual(new[] { H2 }), "MRU: first commit activates H2");

        // Simulate the user pressing Ctrl+Q again after the previous switch completed.
        s.Activated.Clear();
        s.SetKey(NativeMethods.VK_LCONTROL, true);
        s.Press(SwitchMode.AllWindows);
        Check(s.Overlay.Visible, "MRU: reopens");
        Check(Same(Handles(s.Overlay.Items), H2, H1, H3, H4), "MRU: previous target is now first, previous window second");
        Eq(s.Overlay.SelectedIndex, 1, "MRU: highlight goes to previous window (second row)");
        s.SetKey(NativeMethods.VK_LCONTROL, false);
        s.Tick();
        Check(s.Activated.SequenceEqual(new[] { H1 }), "MRU: quick toggle back to previous window");
    }

    // ── Fakes ───────────────────────────────────────────────────────────────────

    private sealed class Scene
    {
        public FakeHotkeys Hotkeys { get; } = new();
        public FakeEnumerator Enumerator { get; } = new();
        public FakeTracker Tracker { get; } = new();
        public FakeOverlay Overlay { get; } = new();
        public Dictionary<IntPtr, AppInfo> Apps { get; } = new();
        public HashSet<IntPtr> Valid { get; } = new();
        public List<IntPtr> Activated { get; } = new();
        public Dictionary<int, bool> Keys { get; } = new();
        public IntPtr Foreground { get; set; }
        public SwitcherController Controller { get; }

        public Scene()
        {
            Controller = new SwitcherController(
                Hotkeys,
                Enumerator,
                Tracker,
                new FakeResolver(Apps),
                Overlay,
                virtualKey => Keys.TryGetValue(virtualKey, out bool down) && down,
                () => Foreground,
                hwnd =>
                {
                    Activated.Add(hwnd);
                    Foreground = hwnd; // simulate a successful foreground switch
                    Tracker.Promote(hwnd);
                },
                hwnd => Valid.Contains(hwnd));
        }

        public void AddWindow(IntPtr handle, string title, uint pid, string identity, string appName)
        {
            Enumerator.Windows.Add(new WindowInfo { Handle = handle, Title = title, ProcessId = pid, ClassName = "Test" });
            Apps[handle] = new AppInfo { Identity = identity, AppName = appName };
        }

        public void SetKey(int virtualKey, bool down) => Keys[virtualKey] = down;
        public void Press(SwitchMode mode) => Controller.SimulateHotkey(mode);
        public void Tick() => Controller.SimulateTimerTick();
    }

    private sealed class FakeHotkeys : IHotkeySource
    {
        public event Action<SwitchMode, uint?>? Pressed;
        public event Action? CancelRequested;

        public Dictionary<SwitchMode, HotkeyGesture> Gestures { get; } = new()
        {
            [SwitchMode.AllWindows] = HotkeyGesture.DefaultAllWindows,
            [SwitchMode.SameApp] = HotkeyGesture.DefaultSameApp,
        };

        public HotkeyGesture? GestureFor(SwitchMode mode) =>
            Gestures.TryGetValue(mode, out var gesture) ? gesture : null;

        public void Press(SwitchMode mode, uint? modifiers = null) => Pressed?.Invoke(mode, modifiers);
        public void Cancel() => CancelRequested?.Invoke();
    }

    private sealed class FakeEnumerator : IWindowEnumerator
    {
        public List<WindowInfo> Windows { get; } = new();
        public List<WindowInfo> Enumerate() => Windows.ToList();
    }

    private sealed class FakeTracker : IWindowTracker
    {
        public List<IntPtr> Mru { get; } = new();
        public List<IntPtr> Promotions { get; } = new();
        public int ObservedCount { get; private set; }

        public void ObserveForeground() => ObservedCount++;

        public void Promote(IntPtr hwnd)
        {
            Promotions.Add(hwnd);
            Mru.Remove(hwnd);
            Mru.Insert(0, hwnd);
        }

        public List<WindowInfo> Order(IReadOnlyList<WindowInfo> windows)
        {
            var byHandle = windows.ToDictionary(w => w.Handle);
            var ordered = new List<WindowInfo>(windows.Count);
            var added = new HashSet<IntPtr>();

            foreach (IntPtr handle in Mru)
            {
                if (byHandle.TryGetValue(handle, out var window) && added.Add(handle))
                {
                    ordered.Add(window);
                }
            }

            foreach (var window in windows)
            {
                if (added.Add(window.Handle)) ordered.Add(window);
            }

            return ordered;
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeResolver : IAppInfoResolver
    {
        private readonly Dictionary<IntPtr, AppInfo> _apps;
        public FakeResolver(Dictionary<IntPtr, AppInfo> apps) => _apps = apps;

        public AppInfo Resolve(WindowInfo window)
        {
            if (_apps.TryGetValue(window.Handle, out var info)) return info;
            return new AppInfo { Identity = "unknown:" + window.ProcessId, AppName = "Unknown " + window.ProcessId };
        }
    }

    private sealed class FakeOverlay : ISwitcherOverlay
    {
        public event Action<int>? ItemPicked;
        public event Action? CancelRequested;

        public bool Visible { get; private set; }
        public List<SwitchItem> Items { get; private set; } = new();
        public int SelectedIndex { get; private set; } = -1;
        public int PresentCount { get; private set; }

        public (double WidthDip, double HeightDip) ComputePanelSize(int itemCount) =>
            (780, 18 + itemCount * 42);

        public void Present(IReadOnlyList<SwitchItem> items, int selectedIndex, double widthDip, double heightDip)
        {
            Visible = true;
            Items = items.ToList();
            SelectedIndex = selectedIndex;
            PresentCount++;
        }

        public void SelectIndex(int index)
        {
            SelectedIndex = index;
        }

        public void HidePanel()
        {
            Visible = false;
        }

        public void Pick(int index) => ItemPicked?.Invoke(index);
        public void Cancel() => CancelRequested?.Invoke();
    }
}
