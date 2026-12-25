using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ContextWin.Models;
using ContextWin.Services;
using ContextWin.UI;

namespace ContextWin.UiPreview;

/// <summary>
/// Development-only preview: builds a real snapshot of the current windows, shows the
/// actual overlay for a moment, renders it (and the settings dialog) to PNGs and exits.
/// Never registers hotkeys and never activates any window.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string outputDir = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "preview");
        Directory.CreateDirectory(outputDir);

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            var enumerator = new WindowEnumerator();
            var resolver = new AppInfoResolver();
            var windows = enumerator.Enumerate();
            var items = new List<SwitchItem>();
            var log = new List<string>();

            foreach (var window in windows)
            {
                var info = resolver.Resolve(window);
                items.Add(SwitchItem.From(window, info));
                log.Add($"{info.AppName} | {window.Title} | {info.Identity} | icon={(info.Icon != null)} | {window.Handle}");
            }

            if (items.Count < 2)
            {
                while (items.Count < 8)
                {
                    int n = items.Count + 1;
                    items.Add(new SwitchItem
                    {
                        Handle = new IntPtr(n),
                        AppName = "示例程序",
                        Title = $"示例窗口标题 {n} — 用来检查版式",
                        Identity = "sample",
                    });
                }
            }

            File.WriteAllLines(Path.Combine(outputDir, "snapshot.txt"), log);

            var foregroundBefore = ContextWin.Interop.NativeMethods.GetForegroundWindow();
            var overlay = new OverlayWindow();
            var size = overlay.ComputePanelSize(items.Count);
            overlay.Present(items, Math.Min(1, items.Count - 1), size.WidthDip, size.HeightDip);
            double opacityWhileBuilding = overlay.Opacity;
            bool visibleWhileBuilding = overlay.IsVisible;
            Wait(700);
            double opacityAfterReveal = overlay.Opacity;
            var foregroundAfter = ContextWin.Interop.NativeMethods.GetForegroundWindow();
            log.Insert(0, $"foregroundUnchanged={foregroundBefore == foregroundAfter}");
            log.Insert(0, $"reveal: opacityWhileBuilding={opacityWhileBuilding}, windowShownWhileTransparent={visibleWhileBuilding}, opacityAfterReveal={opacityAfterReveal}");

            var content = (FrameworkElement)overlay.Content;
            var dpi = VisualTreeHelper.GetDpi(content);
            RenderToPng(content, Path.Combine(outputDir, "overlay-preview.png"));
            Console.WriteLine($"items={items.Count} sizeDip={size.WidthDip:F0}x{size.HeightDip:F0} dpi={dpi.DpiScaleX:F2} foregroundUnchanged={foregroundBefore == foregroundAfter}");

            // Scrolling check: more rows than fit, highlight far down the list.
            var scrollItems = new List<SwitchItem>();
            for (int i = 0; i < 32; i++)
            {
                var template = items[i % items.Count];
                scrollItems.Add(new SwitchItem
                {
                    Handle = new IntPtr(10_000 + i),
                    Title = $"滚动测试行 {i + 1:00} — 高亮项必须自动滚入视野并完整显示",
                    AppName = template.AppName,
                    Identity = "scroll-sample",
                    Icon = template.Icon,
                });
            }

            var scrollSize = overlay.ComputePanelSize(scrollItems.Count);
            overlay.Present(scrollItems, 20, scrollSize.WidthDip, scrollSize.HeightDip);
            double opacityWhileReplacing = overlay.Opacity;
            Wait(350);
            double opacityAfterReplace = overlay.Opacity;
            log.Insert(0, $"replace: opacityWhileReplacing={opacityWhileReplacing}, opacityAfterReplace={opacityAfterReplace}, windowStillShown={overlay.IsVisible}");
            RenderToPng((FrameworkElement)overlay.Content, Path.Combine(outputDir, "overlay-preview-scrolled.png"));
            Console.WriteLine($"scrolled: selected=20 rows=32 sizeDip={scrollSize.WidthDip:F0}x{scrollSize.HeightDip:F0}");

            overlay.HidePanel();
            log.Insert(0, $"hide: opacityAfterHide={overlay.Opacity}, windowStillShown={overlay.IsVisible}");
            overlay.Close();

            var settings = new SettingsWindow(
                HotkeyGesture.DefaultAllWindows,
                HotkeyGesture.DefaultSameApp,
                (_, _) => null)
            {
                ShowActivated = false,
                Left = 0,
                Top = 0,
            };
            settings.Show();
            Wait(500);
            RenderToPng(settings, Path.Combine(outputDir, "settings-preview.png"));
            settings.Close();

            File.WriteAllLines(Path.Combine(outputDir, "snapshot.txt"), log);
            app.Shutdown();
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outputDir, "error.txt"), ex.ToString());
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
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

    private static void RenderToPng(FrameworkElement element, string path, Color? background = null)
    {
        element.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(element);
        int pixelWidth = Math.Max(1, (int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX));
        int pixelHeight = Math.Max(1, (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY));

        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        if (background is { } color)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
            }

            bitmap.Render(visual);
        }

        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        Console.WriteLine(path);
    }
}
