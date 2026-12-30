using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using ContextWin.Models;
using ContextWin.Services;

namespace ContextWin.SelfTest;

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
        bool equal = EqualityComparer<T>.Default.Equals(actual, expected);
        Check(equal, $"{name}: expected <{expected}>, got <{actual}>");
    }

    private static int Main()
    {
        HotkeyTests();
        foreach (bool alt in new[] { false, true })
        foreach (bool win in new[] { false, true })
        {
            var options = new SystemShortcuts(alt, win);
            for (uint mask = 0; mask < 16; mask++)
            {
                SwitchMode? expected = mask == 1 && alt ? SwitchMode.AllWindows :
                    mask == 8 && win ? SwitchMode.SameApp : null;
                Eq(options.Match(mask), expected, $"AltTab={alt} WinTab={win} modifiers={mask}");
            }
        }
        SettingsTests();
        ThemeTests();
        AutoStartTests();
        Console.WriteLine($"SelfTest: {_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }

    private static void HotkeyTests()
    {
        HotkeyGesture all = HotkeyGesture.DefaultAllWindows;
        HotkeyGesture same = HotkeyGesture.DefaultSameApp;
        Check(all.IsValid, "default all-windows gesture valid");
        Check(same.IsValid, "default same-app gesture valid");
        Check(all != same, "defaults differ");
        Eq(all.Display, "Ctrl+Q", "default all display");
        Eq(same.Display, "Ctrl+Shift+Q", "default same display");

        Check(HotkeyGesture.TryParse("Ctrl+Q", out var g) && g.Display == "Ctrl+Q" && g.Modifiers == HotkeyGesture.ModControl && g.VirtualKey == 0x51, "parse Ctrl+Q");
        Check(HotkeyGesture.TryParse("ctrl+shift+q", out g) && g.Display == "Ctrl+Shift+Q", "parse lowercase ctrl+shift+q");
        Check(HotkeyGesture.TryParse("Alt + F5", out g) && g.Display == "Alt+F5" && g.VirtualKey == 0x74, "parse Alt+F5");
        Check(HotkeyGesture.TryParse("Win+`", out g) && g.Display == "Win+`" && g.VirtualKey == 0xC0, "parse Win+backtick");
        Check(HotkeyGesture.TryParse("Ctrl+Num5", out g) && g.Display == "Ctrl+Num5" && g.VirtualKey == 0x65, "parse Ctrl+Num5");
        Check(HotkeyGesture.TryParse("Ctrl+Shift+Alt+Win+Q", out g) && g.Display == "Ctrl+Shift+Alt+Win+Q", "parse all modifiers");
        Check(HotkeyGesture.TryParse("Ctrl+Shift+Tab", out g) && g.Display == "Ctrl+Shift+Tab", "parse Ctrl+Shift+Tab");
        Check(HotkeyGesture.TryParse("Ctrl+OemTilde", out g) && g.Display == "Ctrl+`", "parse OemTilde alias");

        string[] invalid =
        {
            "", "   ", "Q", "Ctrl", "Ctrl+", "+", "Foo+Q", "Ctrl+Mouse1", "Ctrl+Shift+",
            "Ctrl+VKFF", "Alt+LeftCtrl", "Ctrl++",
        };
        foreach (string text in invalid)
        {
            Check(!HotkeyGesture.TryParse(text, out _), $"reject invalid gesture <{text}>");
        }

        Check(!new HotkeyGesture(0, 0x51).IsValid, "no modifier is invalid");
        Check(!new HotkeyGesture(HotkeyGesture.ModControl, 0x00).IsValid, "no key is invalid");

        // Round trip a sample of supported key names and combos.
        foreach (string combo in new[]
                 {
                     "Ctrl+A", "Ctrl+Z", "Ctrl+0", "Ctrl+9", "Ctrl+F1", "Ctrl+F12", "Ctrl+F24",
                     "Ctrl+Space", "Ctrl+Enter", "Alt+Esc", "Shift+Backspace", "Ctrl+Insert",
                     "Ctrl+Delete", "Ctrl+Home", "Ctrl+End", "Ctrl+PageUp", "Ctrl+PageDown",
                     "Ctrl+Up", "Ctrl+Down", "Ctrl+Left", "Ctrl+Right", "Ctrl+PrintScreen",
                     "Ctrl+Pause", "Ctrl+ScrollLock", "Ctrl+CapsLock", "Ctrl+NumLock",
                     "Ctrl+Num0", "Ctrl+Num9", "Ctrl+NumMul", "Ctrl+NumAdd", "Ctrl+NumSub",
                     "Ctrl+NumDec", "Ctrl+NumDiv", "Ctrl+-", "Ctrl+=", "Ctrl+[", "Ctrl+]",
                     "Ctrl+\\", "Ctrl+;", "Ctrl+'", "Ctrl+,", "Ctrl+.", "Ctrl+/",
                 })
        {
            bool ok = HotkeyGesture.TryParse(combo, out var parsed) && parsed.Display == combo && parsed.IsValid;
            Check(ok, $"roundtrip {combo}");
        }
    }

    private static void SettingsTests()
    {
        string dir = Path.Combine(Path.GetTempPath(), "contextwin-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(dir);
            AppSettings defaults = store.Load();
            Eq(defaults.AllWindowsHotkey, "Ctrl+Q", "fresh load all default");
            Eq(defaults.SameAppHotkey, "Ctrl+Shift+Q", "fresh load same default");
            Eq(defaults.Theme, "System", "fresh load theme default System");
            Check(defaults.AutoStart, "fresh load AutoStart default true");

            Check(!defaults.CaptureAltTab && !defaults.CaptureWinTab, "system shortcuts off by default");
            var custom = new AppSettings
            {
                AllWindowsHotkey = "Alt+F1",
                SameAppHotkey = "Ctrl+Shift+E",
                BlockWinStart = true,
                CaptureAltTab = true,
                Theme = "Light",
                AutoStart = false,
            };
            Check(store.Save(custom), "save settings");
            AppSettings loaded = store.Load();
            Eq(loaded.AllWindowsHotkey, "Alt+F1", "reload all");
            Eq(loaded.SameAppHotkey, "Ctrl+Shift+E", "reload same");
            Eq(loaded.Theme, "Light", "reload theme");
            Check(!loaded.AutoStart, "reload AutoStart false");

            Check(loaded.BlockWinStart && !defaults.BlockWinStart, "enable blocking standalone Win");
            Check(loaded.CaptureAltTab && !loaded.CaptureWinTab, "reload only Alt+Tab");
            loaded.CaptureAltTab = false;
            loaded.CaptureWinTab = true;
            Check(store.Save(loaded), "save only Win+Tab");
            loaded = store.Load();
            Check(!loaded.CaptureAltTab && loaded.CaptureWinTab, "reload only Win+Tab");

            // Settings written by versions before Theme/AutoStart existed must keep the defaults.
            File.WriteAllText(store.FilePath, "{\"AllWindowsHotkey\":\"Ctrl+Alt+Q\",\"SameAppHotkey\":\"Ctrl+Alt+W\"}");
            loaded = store.Load();
            Eq(loaded.AllWindowsHotkey, "Ctrl+Alt+Q", "old settings keep all hotkey");
            Check(!loaded.CaptureAltTab && !loaded.CaptureWinTab, "old settings leave both shortcuts off");
            Eq(loaded.Theme, "System", "old settings get theme default System");
            Check(loaded.AutoStart, "old settings get AutoStart default true");

            File.WriteAllText(store.FilePath, JsonSerializer.Serialize(new AppSettings { Theme = "Neon" }));
            loaded = store.Load();
            Eq(loaded.Theme, "System", "invalid theme normalized to System");

            File.WriteAllText(store.FilePath, "{ definitely not json");
            loaded = store.Load();
            Eq(loaded.AllWindowsHotkey, "Ctrl+Q", "corrupt json -> all default");
            Eq(loaded.SameAppHotkey, "Ctrl+Shift+Q", "corrupt json -> same default");

            File.WriteAllText(store.FilePath, JsonSerializer.Serialize(new AppSettings
            {
                AllWindowsHotkey = "Ctrl+Q",
                SameAppHotkey = "Ctrl+Q",
            }));
            loaded = store.Load();
            Check(loaded.AllWindowsHotkey != loaded.SameAppHotkey, "duplicate hotkeys normalized");
            Eq(loaded.AllWindowsHotkey, "Ctrl+Q", "duplicate Ctrl+Q -> all reset to default");
            Eq(loaded.SameAppHotkey, "Ctrl+Shift+Q", "duplicate Ctrl+Q -> same reset to default");

            File.WriteAllText(store.FilePath, JsonSerializer.Serialize(new AppSettings
            {
                AllWindowsHotkey = "Ctrl+Shift+Q",
                SameAppHotkey = "Ctrl+Shift+Q",
            }));
            loaded = store.Load();
            Eq(loaded.AllWindowsHotkey, "Ctrl+Q", "duplicate Ctrl+Shift+Q -> all reset to default");
            Eq(loaded.SameAppHotkey, "Ctrl+Shift+Q", "duplicate Ctrl+Shift+Q -> same reset to default");

            File.WriteAllText(store.FilePath, JsonSerializer.Serialize(new AppSettings
            {
                AllWindowsHotkey = "Q",
                SameAppHotkey = "bogus+1",
            }));
            loaded = store.Load();
            Eq(loaded.AllWindowsHotkey, "Ctrl+Q", "invalid all hotkey -> default");
            Eq(loaded.SameAppHotkey, "Ctrl+Shift+Q", "invalid same hotkey -> default");
        }
        finally
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch
            {
                // best-effort cleanup of the temp directory
            }
        }
    }

    private static void ThemeTests()
    {
        Eq(ThemeManager.ParsePreference("light"), ThemePreference.Light, "parse theme light");
        Eq(ThemeManager.ParsePreference("DARK"), ThemePreference.Dark, "parse theme dark");
        Eq(ThemeManager.ParsePreference("System"), ThemePreference.System, "parse theme system");
        Eq(ThemeManager.ParsePreference("nonsense"), ThemePreference.System, "invalid theme -> system");
        Eq(ThemeManager.ParsePreference(null), ThemePreference.System, "null theme -> system");

        Eq(ThemeManager.Resolve(ThemePreference.Light), AppTheme.Light, "resolve forced light");
        Eq(ThemeManager.Resolve(ThemePreference.Dark), AppTheme.Dark, "resolve forced dark");

        ThemePalette dark = ThemeManager.GetPalette(AppTheme.Dark);
        ThemePalette light = ThemeManager.GetPalette(AppTheme.Light);
        Check(dark.RowTitle != light.RowTitle, "dark/light palettes provide different row title brushes");
        Check(dark.OverlayTint != light.OverlayTint, "dark/light palettes provide different overlay tints");
        Check(dark.WindowBackground != light.WindowBackground, "dark/light palettes provide different window backgrounds");
        Check(dark.OverlayFallback.IsFrozen && light.OverlayFallback.IsFrozen, "palette brushes are frozen");
    }

    private static void AutoStartTests()
    {
        string testKey = @"Software\ContextWinSelfTest\" + Guid.NewGuid().ToString("N");
        try
        {
            Check(AutoStartService.TrySet(true, testKey, "ContextWinTest", out string? error),
                "autostart enable succeeds" + (error != null ? ": " + error : string.Empty));
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(testKey))
            {
                string? command = key?.GetValue("ContextWinTest") as string;
                Eq(command, "\"" + Environment.ProcessPath + "\"", "autostart stores quoted executable path");
            }

            Check(AutoStartService.TrySet(false, testKey, "ContextWinTest", out error),
                "autostart disable succeeds" + (error != null ? ": " + error : string.Empty));
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(testKey))
            {
                Check(key?.GetValue("ContextWinTest") == null, "autostart value removed when disabled");
            }

            Check(AutoStartService.TrySet(false, testKey, "ContextWinTest", out error), "autostart disable is idempotent");
        }
        finally
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(testKey, false);
            }
            catch
            {
                // best-effort cleanup of the isolated test subkey
            }
        }
    }
}
