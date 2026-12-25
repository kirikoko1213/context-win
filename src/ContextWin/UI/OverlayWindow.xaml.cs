using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ContextWin.Interop;
using ContextWin.Models;
using ContextWin.Services;

namespace ContextWin.UI;

/// <summary>
/// The dense, text-only switcher panel. It is shown without activation (WS_EX_NOACTIVATE)
/// so the foreground window - and therefore the MRU order - never changes while it is open.
/// </summary>
public partial class OverlayWindow : Window, ISwitcherOverlay
{
    public const double PanelWidthDip = 780;
    public const double RowHeightDip = 42;
    public const double ChromeHeightDip = 18; // padding 8 top + 8 bottom + border 1 top + 1 bottom

    private IntPtr _hwnd;

    // The window is shown only once (invisible, Opacity 0) and then reused: it is never
    // Hide()n/Show()n between sessions. Showing a previously hidden layered window makes
    // DWM present its stale surface for one frame, which is what caused the previous
    // list to flash before the new one. Keeping it shown and transparent lets WPF refresh
    // the layered surface while it is invisible; the new list is revealed in one step.
    private bool _shownOnce;
    private bool _panelOpen;
    private int _presentToken;
    private bool _clickThrough;

    /// <summary>Raised when a row is clicked (zero-based index).</summary>
    public event Action<int>? ItemPicked;

    /// <summary>Raised when the user right-clicks the panel.</summary>
    public event Action? CancelRequested;

    public OverlayWindow()
    {
        InitializeComponent();
        ShowActivated = false;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyNoActivateStyles();
        };
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        ApplyNoActivateStyles();
    }

    private void ApplyNoActivateStyles()
    {
        if (_hwnd == IntPtr.Zero) return;
        long exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    /// <summary>
    /// While idle the window is transparent (Opacity 0) but still shown; WS_EX_TRANSPARENT
    /// guarantees that this invisible window can never intercept mouse clicks meant for
    /// the windows underneath it. It is cleared again before the panel is revealed.
    /// </summary>
    private void SetClickThrough(bool enabled)
    {
        if (_hwnd == IntPtr.Zero || _clickThrough == enabled) return;
        long exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        if (enabled)
        {
            exStyle |= NativeMethods.WS_EX_TRANSPARENT;
        }
        else
        {
            exStyle &= ~(long)NativeMethods.WS_EX_TRANSPARENT;
        }

        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
        _clickThrough = enabled;
    }

    /// <summary>Window width/height in DIPs for a list of the given item count, on the monitor under the cursor.</summary>
    public (double WidthDip, double HeightDip) ComputePanelSize(int itemCount)
    {
        var monitor = GetCursorMonitor();
        double workWidthDip = monitor.Work.Width * 96.0 / monitor.DpiX;
        double workHeightDip = monitor.Work.Height * 96.0 / monitor.DpiY;

        double maxHeightDip = workHeightDip * 0.72;
        double widthDip = Math.Min(PanelWidthDip, Math.Max(360, workWidthDip - 48));
        double heightDip = Math.Min(ChromeHeightDip + itemCount * RowHeightDip, maxHeightDip);
        heightDip = Math.Max(heightDip, ChromeHeightDip + 2 * RowHeightDip); // at least two rows when possible
        heightDip = Math.Min(heightDip, maxHeightDip);
        return (widthDip, heightDip);
    }

    /// <summary>Shows the panel with a fresh item list and selection. Does not activate the window.</summary>
    public void Present(IReadOnlyList<SwitchItem> items, int selectedIndex, double widthDip, double heightDip)
    {
        int token = ++_presentToken;
        _panelOpen = true;

        // Stay invisible while the new list is installed, laid out, scrolled and positioned.
        Opacity = 0;
        SetClickThrough(false);

        Width = widthDip;
        Height = heightDip;

        Rows.ItemsSource = items;
        Rows.SelectedIndex = selectedIndex;

        if (!_shownOnce)
        {
            // First show only: the window is fully transparent right now. ShowActivated=False
            // and WS_EX_NOACTIVATE keep the foreground unchanged. From now on the window stays
            // shown (transparent when idle) so no stale surface can ever be presented.
            Show();
            _shownOnce = true;
        }

        UpdateLayout();
        ScrollSelectionIntoView(selectedIndex);
        PositionAtCursorMonitor(widthDip, heightDip);

        // DispatcherPriority.Loaded is below Render: WPF renders the complete new content to
        // the still-transparent layered window first, then the next frame turns Opacity to 1
        // and the panel appears atomically with the new list (no old frame in between).
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (token == _presentToken && _panelOpen)
            {
                Opacity = 1;
            }
        }));
    }

    public void SelectIndex(int index)
    {
        if (Rows.Items.Count == 0) return;
        if (index < 0 || index >= Rows.Items.Count) return;
        Rows.SelectedIndex = index;
        ScrollSelectionIntoView(index);
    }

    public void HidePanel()
    {
        _panelOpen = false;
        _presentToken++; // cancels any pending reveal from Present

        // Never Hide() the window: just make it fully transparent and clear the list.
        // The next Present() installs fresh content while it is still invisible.
        Opacity = 0;
        SetClickThrough(true);
        Rows.ItemsSource = null;
    }

    private void ScrollSelectionIntoView(int index)
    {
        if (index < 0 || index >= Rows.Items.Count) return;
        var item = Rows.Items[index];
        if (item != null)
        {
            Rows.ScrollIntoView(item);
        }
    }

    private void PositionAtCursorMonitor(double widthDip, double heightDip)
    {
        if (_hwnd == IntPtr.Zero) return;
        var monitor = GetCursorMonitor();

        int widthPx = Math.Max(1, (int)Math.Round(widthDip * monitor.DpiX / 96.0));
        int heightPx = Math.Max(1, (int)Math.Round(heightDip * monitor.DpiY / 96.0));
        int x = monitor.Work.Left + (monitor.Work.Width - widthPx) / 2;
        int y = monitor.Work.Top + (monitor.Work.Height - heightPx) / 2;

        NativeMethods.SetWindowPos(
            _hwnd, NativeMethods.HWND_TOPMOST, x, y, widthPx, heightPx,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_NOOWNERZORDER);
    }

    private readonly record struct MonitorData(NativeMethods.RECT Work, uint DpiX, uint DpiY);

    private static MonitorData GetCursorMonitor()
    {
        NativeMethods.GetCursorPos(out NativeMethods.POINT cursor);
        IntPtr monitor = NativeMethods.MonitorFromPoint(cursor, NativeMethods.MONITOR_DEFAULTTONEAREST);

        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfoW(monitor, ref info))
        {
            int sw = Math.Max(1, (int)SystemParameters.PrimaryScreenWidth);
            int sh = Math.Max(1, (int)SystemParameters.PrimaryScreenHeight);
            info.rcWork = new NativeMethods.RECT { Left = 0, Top = 0, Right = sw, Bottom = sh };
        }

        uint dpiX = 96, dpiY = 96;
        if (monitor != IntPtr.Zero)
        {
            try
            {
                if (NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dx, out uint dy) != 0 || dx == 0)
                {
                    dx = 96;
                    dy = 96;
                }
                dpiX = dx;
                dpiY = dy == 0 ? dx : dy;
            }
            catch
            {
                dpiX = dpiY = 96;
            }
        }

        return new MonitorData(info.rcWork, dpiX, dpiY);
    }

    private void Rows_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Handle the click ourselves so the ListBox selection never diverges from
        // the controller's selection index.
        e.Handled = true;
    }

    private void Rows_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.OriginalSource is DependencyObject source)
        {
            var container = ItemsControl.ContainerFromElement(Rows, source) as ListBoxItem;
            if (container != null)
            {
                int index = Rows.ItemContainerGenerator.IndexFromContainer(container);
                if (index >= 0) ItemPicked?.Invoke(index);
            }
        }
    }

    private void Rows_OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CancelRequested?.Invoke();
    }
}
