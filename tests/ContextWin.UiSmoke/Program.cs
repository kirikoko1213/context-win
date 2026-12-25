using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ContextWin.Interop;
using ContextWin.Models;
using ContextWin.Services;

namespace ContextWin.UiSmoke;

/// <summary>
/// Windows-only smoke test for the native pieces that cannot be faked headlessly:
/// window enumeration, foreground activation (including restoring a minimized window) and
/// the foreground WinEvent hook that maintains MRU order.
///
/// It creates three of its own small windows, briefly gives them focus, verifies the
/// native behaviour, then restores the previously active window and closes everything.
/// </summary>
internal static class Program
{
    private static int _failed;
    private static readonly List<string> Log = new();

    private static void Check(bool condition, string name)
    {
        Log.Add((condition ? "PASS " : "FAIL ") + name);
        if (!condition) _failed++;
    }

    [STAThread]
    private static int Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        IntPtr originalForeground = NativeMethods.GetForegroundWindow();
        WindowTracker? tracker = null;
        var windows = new List<Window>();

        try
        {
            for (int i = 0; i < 3; i++)
            {
                var window = new Window
                {
                    Title = $"ContextWin Smoke {i}",
                    Width = 360,
                    Height = 220,
                    Left = 80 + i * 60,
                    Top = 80 + i * 60,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    ShowActivated = false,
                };
                window.Show();
                windows.Add(window);
            }

            Wait(250);
            IntPtr h0 = new WindowInteropHelper(windows[0]).Handle;
            IntPtr h1 = new WindowInteropHelper(windows[1]).Handle;
            IntPtr h2 = new WindowInteropHelper(windows[2]).Handle;

            // 1. Enumeration sees our real windows when own-process exclusion is turned off.
            var all = new WindowEnumerator(excludeOwnProcess: false).Enumerate();
            var allHandles = all.Select(w => w.Handle).ToHashSet();
            Check(allHandles.Contains(h0) && allHandles.Contains(h1) && allHandles.Contains(h2),
                "enumerator finds all three test windows (excludeOwnProcess=false)");
            Check(all.First(w => w.Handle == h0).Title == "ContextWin Smoke 0", "enumerator reads window title");

            var production = new WindowEnumerator().Enumerate();
            Check(production.All(w => w.Handle != h0 && w.Handle != h1 && w.Handle != h2),
                "production enumerator excludes the program's own windows");

            // 2. Foreground activation of a normal window.
            bool activated0 = ForegroundActivator.Activate(h0);
            Wait(180);
            Check(activated0, "ForegroundActivator reports success for window 0");
            Check(NativeMethods.GetForegroundWindow() == h0, "window 0 is now the foreground window");

            bool activated1 = ForegroundActivator.Activate(h1);
            Wait(180);
            Check(activated1 && NativeMethods.GetForegroundWindow() == h1, "window 1 is now the foreground window");

            // 3. Minimized windows are restored and activated.
            NativeMethods.ShowWindow(h1, 6 /* SW_MINIMIZE */);
            Wait(180);
            Check(NativeMethods.IsIconic(h1), "window 1 is minimized before restore test");
            bool activated1Again = ForegroundActivator.Activate(h1);
            Wait(180);
            Check(activated1Again && !NativeMethods.IsIconic(h1), "minimized window 1 is restored");
            Check(NativeMethods.GetForegroundWindow() == h1, "restored window 1 is foreground");

            // 4. Foreground hook updates the MRU order by itself.
            tracker = new WindowTracker();
            ForegroundActivator.Activate(h0);
            Wait(250);
            ForegroundActivator.Activate(h2);
            Wait(250);

            var ownWindows = new WindowEnumerator(excludeOwnProcess: false).Enumerate()
                .Where(w => w.Handle == h0 || w.Handle == h1 || w.Handle == h2)
                .ToList();
            var ordered = tracker.Order(ownWindows);
            Log.Add("MRU order: " + string.Join(" > ", ordered.Select(w => w.Title)));
            Check(ordered.Count == 3, "tracker keeps all three windows");
            Check(ordered[0].Handle == h2, "foreground hook promotes the newest foreground window (h2) to MRU head");
            Check(ordered[1].Handle == h0, "previous foreground window (h0) is second in MRU");
            Check(ordered[2].Handle == h1, "oldest foreground window (h1) is last in MRU");
        }
        catch (Exception ex)
        {
            Log.Add("EXCEPTION " + ex);
            _failed++;
        }
        finally
        {
            tracker?.Dispose();
            foreach (var window in windows)
            {
                try
                {
                    window.Close();
                }
                catch
                {
                    // ignored
                }
            }

            // Restore whatever the user had in front before this smoke test.
            if (originalForeground != IntPtr.Zero)
            {
                try
                {
                    ForegroundActivator.Activate(originalForeground);
                }
                catch
                {
                    // ignored
                }
            }

            Wait(120);
            string outputPath = Environment.GetEnvironmentVariable("CONTEXTWIN_SMOKE_LOG")
                ?? Path.Combine(AppContext.BaseDirectory, "uismoke.txt");
            try
            {
                File.WriteAllLines(outputPath, Log);
            }
            catch
            {
                // ignored
            }

            Console.WriteLine(string.Join(Environment.NewLine, Log));
            Console.WriteLine($"UiSmoke: {(Log.Count(l => l.StartsWith("PASS ")))} passed, {_failed} failed");
            app.Shutdown();
        }

        return _failed == 0 ? 0 : 1;
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
