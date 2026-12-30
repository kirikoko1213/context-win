using System.Diagnostics;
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
/// actual overlay in dark and light themes, renders everything to PNGs and exits.
/// Never registers hotkeys and never activates any window.
/// Add --demo-wallpaper to place a colourful window behind the panel for judging the
/// frosted-glass backdrop.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool demoWallpaper = args.Contains("--demo-wallpaper");
        string outputDir = args.Length > 0 && !args[0].StartsWith("--")
            ? args[0]
            : Path.Combine(AppContext.BaseDirectory, "preview");
        Directory.CreateDirectory(outputDir);

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Window? wallpaper = null;
        var log = new List<string>();

        try
        {
            var enumerator = new WindowEnumerator();
            var resolver = new AppInfoResolver();
            var windows = enumerator.Enumerate();
            var items = new List<SwitchItem>();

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

            if (demoWallpaper)
            {
                wallpaper = CreateDemoWallpaper();
                wallpaper.Show();
                Wait(300);
            }

            var foregroundBefore = ContextWin.Interop.NativeMethods.GetForegroundWindow();
            var overlay = new OverlayWindow();
            var size = overlay.ComputePanelSize(items.Count);
            var scrollItems = BuildScrollItems(items);
            var scrollSize = overlay.ComputePanelSize(scrollItems.Count);

            foreach (AppTheme theme in new[] { AppTheme.Dark, AppTheme.Light })
            {
                string name = theme.ToString().ToLowerInvariant();
                overlay.ThemePreference = theme == AppTheme.Light ? ThemePreference.Light : ThemePreference.Dark;

                var presentWatch = Stopwatch.StartNew();
                overlay.Present(items, Math.Min(1, items.Count - 1), size.WidthDip, size.HeightDip);
                presentWatch.Stop();
                double opacityWhileBuilding = overlay.Opacity;
                bool visibleWhileBuilding = overlay.IsVisible;
                Wait(600);
                double opacityAfterReveal = overlay.Opacity;

                if (overlay.DebugBackdropImage is BitmapSource backdropImage)
                {
                    SavePng(backdropImage, Path.Combine(outputDir, $"backdrop-{name}.png"));
                    log.Insert(0, $"{name}: backdrop={backdropImage.PixelWidth}x{backdropImage.PixelHeight}");
                }
                else
                {
                    log.Insert(0, $"{name}: backdrop=null");
                }

                log.Insert(0, $"{name}: firstPresentMs={presentWatch.ElapsedMilliseconds}");
                log.Insert(0, $"{name}: reveal opacityWhileBuilding={opacityWhileBuilding}, windowShownWhileTransparent={visibleWhileBuilding}, opacityAfterReveal={opacityAfterReveal}");

                var content = (FrameworkElement)overlay.Content;
                var dpi = VisualTreeHelper.GetDpi(content);
                RenderToPng(content, Path.Combine(outputDir, $"overlay-preview-{name}.png"));
                Console.WriteLine($"[{name}] items={items.Count} sizeDip={size.WidthDip:F0}x{size.HeightDip:F0} dpi={dpi.DpiScaleX:F2} firstPresentMs={presentWatch.ElapsedMilliseconds} opacity {opacityWhileBuilding}->{opacityAfterReveal}");

                overlay.HidePanel();
                log.Insert(0, $"{name}: hide opacity={overlay.Opacity}, windowStillShown={overlay.IsVisible}");
                Wait(150);

                var reopenWatch = Stopwatch.StartNew();
                overlay.Present(scrollItems, 20, scrollSize.WidthDip, scrollSize.HeightDip);
                reopenWatch.Stop();
                double opacityWhileReopening = overlay.Opacity;
                Wait(320);
                double opacityAfterReopen = overlay.Opacity;
                log.Insert(0, $"{name}: reopenPresentMs={reopenWatch.ElapsedMilliseconds}, opacity {opacityWhileReopening}->{opacityAfterReopen}");
                RenderToPng((FrameworkElement)overlay.Content, Path.Combine(outputDir, $"overlay-preview-scrolled-{name}.png"));
                overlay.HidePanel();
                Wait(150);
            }

            var foregroundAfter = ContextWin.Interop.NativeMethods.GetForegroundWindow();
            log.Insert(0, $"foregroundUnchanged={foregroundBefore == foregroundAfter}");
            Console.WriteLine($"foregroundUnchanged={foregroundBefore == foregroundAfter}");

            overlay.Close();
            if (wallpaper != null)
            {
                wallpaper.Close();
                wallpaper = null;
            }

            foreach (AppTheme theme in new[] { AppTheme.Dark, AppTheme.Light })
            {
                string name = theme.ToString().ToLowerInvariant();
                var settings = new SettingsWindow(
                    HotkeyGesture.DefaultAllWindows,
                    HotkeyGesture.DefaultSameApp,
                    theme == AppTheme.Light ? ThemePreference.Light : ThemePreference.Dark,
                    true,
                    default,
                    (_, _, _, _, _) => null)
                {
                    ShowActivated = false,
                    Left = 0,
                    Top = 0,
                };
                settings.Show();
                Wait(350);
                RenderToPng(settings, Path.Combine(outputDir, $"settings-preview-{name}.png"));
                settings.Close();
            }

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

    private static List<SwitchItem> BuildScrollItems(List<SwitchItem> items)
    {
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

        return scrollItems;
    }

    private static Window CreateDemoWallpaper()
    {
        var window = new Window
        {
            Title = "ContextWin preview wallpaper",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Left = 0,
            Top = 0,
            Width = SystemParameters.PrimaryScreenWidth,
            Height = SystemParameters.PrimaryScreenHeight,
            Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromRgb(0x23, 0x0F, 0x5A), 0.0),
                    new GradientStop(Color.FromRgb(0x9B, 0x24, 0x7A), 0.38),
                    new GradientStop(Color.FromRgb(0xE7, 0x5F, 0x32), 0.72),
                    new GradientStop(Color.FromRgb(0xF4, 0xB5, 0x3A), 1.0),
                },
                new Point(0, 0), new Point(1, 1)),
        };

        var canvas = new System.Windows.Controls.Canvas();
        window.Content = canvas;

        void AddBlob(double left, double top, double size, Color color)
        {
            var ellipse = new System.Windows.Shapes.Ellipse
            {
                Width = size,
                Height = size,
                Fill = new RadialGradientBrush(color, Color.FromArgb(0, color.R, color.G, color.B)),
            };
            System.Windows.Controls.Canvas.SetLeft(ellipse, left);
            System.Windows.Controls.Canvas.SetTop(ellipse, top);
            canvas.Children.Add(ellipse);
        }

        AddBlob(80, 60, 760, Color.FromRgb(0x35, 0xE0, 0xD0));
        AddBlob(900, -80, 700, Color.FromRgb(0xFF, 0xE0, 0x6A));
        AddBlob(520, 420, 900, Color.FromRgb(0xFF, 0x4F, 0x9A));
        AddBlob(-120, 560, 720, Color.FromRgb(0x5B, 0x7C, 0xFF));

        return window;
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

    private static void SavePng(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void RenderToPng(FrameworkElement element, string path)
    {
        element.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(element);
        int pixelWidth = Math.Max(1, (int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX));
        int pixelHeight = Math.Max(1, (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY));

        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(element);
        SavePng(bitmap, path);
        Console.WriteLine(path);
    }
}
