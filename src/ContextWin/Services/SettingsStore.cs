using System.IO;
using System.Text.Json;
using ContextWin.Models;

namespace ContextWin.Services;

public sealed class AppSettings
{
    public bool CaptureAltTab { get; set; }
    public bool CaptureWinTab { get; set; }
    public bool BlockWinStart { get; set; }
    public string AllWindowsHotkey { get; set; } = "Ctrl+Q";
    public string SameAppHotkey { get; set; } = "Ctrl+Shift+Q";

    /// <summary>"System" (follow Windows app mode), "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";

    /// <summary>Register under HKCU\...\Run on startup (enabled by default).</summary>
    public bool AutoStart { get; set; } = true;
}

/// <summary>Loads/saves %APPDATA%\ContextWin\settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public string FilePath { get; }

    public SettingsStore(string? baseDirectory = null)
    {
        string dir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ContextWin");
        FilePath = Path.Combine(dir, "settings.json");
    }

    public AppSettings Load()
    {
        AppSettings? loaded = null;
        try
        {
            if (File.Exists(FilePath))
            {
                loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions);
            }
        }
        catch
        {
            loaded = null;
        }

        var settings = loaded ?? new AppSettings();
        var defaults = new AppSettings();

        // Normalize the theme; also handles old settings files without Theme/AutoStart
        // (property initializers keep Theme = "System" and AutoStart = true).
        settings.Theme = ThemeManager.ToStorageValue(ThemeManager.ParsePreference(settings.Theme));

        if (!HotkeyGesture.TryParse(settings.AllWindowsHotkey, out var all) || !all.IsValid)
        {
            settings.AllWindowsHotkey = defaults.AllWindowsHotkey;
            HotkeyGesture.TryParse(settings.AllWindowsHotkey, out all);
        }

        if (!HotkeyGesture.TryParse(settings.SameAppHotkey, out var same) || !same.IsValid)
        {
            settings.SameAppHotkey = defaults.SameAppHotkey;
            HotkeyGesture.TryParse(settings.SameAppHotkey, out same);
        }

        if (all == same)
        {
            // A hand-edited/corrupt file can leave both modes on the same chord; reset both.
            settings.AllWindowsHotkey = defaults.AllWindowsHotkey;
            settings.SameAppHotkey = defaults.SameAppHotkey;
        }

        return settings;
    }

    public bool Save(AppSettings settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tmp, FilePath, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
