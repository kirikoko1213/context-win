using System.Windows;
using System.Windows.Media;
using ContextWin.Models;
using Microsoft.Win32;

namespace ContextWin.Services;

/// <summary>All brushes needed by the overlay and the settings window for one effective theme.</summary>
public sealed class ThemePalette
{
    // Overlay
    public SolidColorBrush OverlayFallback { get; init; } = null!;
    public LinearGradientBrush OverlayTint { get; init; } = null!;
    public SolidColorBrush OverlayBorder { get; init; } = null!;
    public SolidColorBrush RowAppName { get; init; } = null!;
    public SolidColorBrush RowTitle { get; init; } = null!;
    public SolidColorBrush RowSelectedBackground { get; init; } = null!;
    public SolidColorBrush RowSelectedAppName { get; init; } = null!;
    public SolidColorBrush RowSelectedTitle { get; init; } = null!;

    // Settings window
    public SolidColorBrush WindowBackground { get; init; } = null!;
    public SolidColorBrush TextPrimary { get; init; } = null!;
    public SolidColorBrush TextSecondary { get; init; } = null!;
    public SolidColorBrush TextMuted { get; init; } = null!;
    public SolidColorBrush HotkeyBoxBackground { get; init; } = null!;
    public SolidColorBrush HotkeyBoxBorder { get; init; } = null!;
    public SolidColorBrush HotkeyBoxFocusBorder { get; init; } = null!;
    public SolidColorBrush ButtonForeground { get; init; } = null!;
    public SolidColorBrush ButtonSecondaryBackground { get; init; } = null!;
    public SolidColorBrush ButtonSecondaryBorder { get; init; } = null!;
    public SolidColorBrush ButtonSecondaryHover { get; init; } = null!;
    public SolidColorBrush ButtonSecondaryPressed { get; init; } = null!;
    public SolidColorBrush Accent { get; init; } = null!;
    public SolidColorBrush AccentBorder { get; init; } = null!;
    public SolidColorBrush AccentHover { get; init; } = null!;
    public SolidColorBrush AccentPressed { get; init; } = null!;
    public SolidColorBrush ButtonPrimaryForeground { get; init; } = null!;
    public SolidColorBrush ErrorForeground { get; init; } = null!;
    public SolidColorBrush SegmentBackground { get; init; } = null!;
}

/// <summary>Resolves the effective light/dark theme and supplies the matching palette.</summary>
public static class ThemeManager
{
    private static readonly ThemePalette DarkPalette = CreateDark();
    private static readonly ThemePalette LightPalette = CreateLight();

    public static ThemePreference ParsePreference(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "light" => ThemePreference.Light,
        "dark" => ThemePreference.Dark,
        _ => ThemePreference.System,
    };

    public static string ToStorageValue(ThemePreference preference) => preference switch
    {
        ThemePreference.Light => "Light",
        ThemePreference.Dark => "Dark",
        _ => "System",
    };

    /// <summary>Reads the Windows "app mode" setting: AppsUseLightTheme (0 = dark, 1 = light).</summary>
    public static AppTheme GetSystemTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value != 0 ? AppTheme.Light : AppTheme.Dark;
            }
        }
        catch
        {
            // Registry unavailable: use the app's traditional dark look.
        }

        return AppTheme.Dark;
    }

    public static AppTheme Resolve(ThemePreference preference) => preference switch
    {
        ThemePreference.Light => AppTheme.Light,
        ThemePreference.Dark => AppTheme.Dark,
        _ => GetSystemTheme(),
    };

    public static ThemePalette GetPalette(AppTheme theme) =>
        theme == AppTheme.Light ? LightPalette : DarkPalette;

    /// <summary>Publishes all settings-window brushes into a window's ResourceDictionary.</summary>
    public static void ApplySettingsResources(ResourceDictionary resources, AppTheme theme)
    {
        ThemePalette p = GetPalette(theme);
        resources["WindowBackgroundBrush"] = p.WindowBackground;
        resources["TextPrimaryBrush"] = p.TextPrimary;
        resources["TextSecondaryBrush"] = p.TextSecondary;
        resources["TextMutedBrush"] = p.TextMuted;
        resources["HotkeyBoxBackgroundBrush"] = p.HotkeyBoxBackground;
        resources["HotkeyBoxBorderBrush"] = p.HotkeyBoxBorder;
        resources["HotkeyBoxFocusBorderBrush"] = p.HotkeyBoxFocusBorder;
        resources["ButtonForegroundBrush"] = p.ButtonForeground;
        resources["ButtonSecondaryBackgroundBrush"] = p.ButtonSecondaryBackground;
        resources["ButtonSecondaryBorderBrush"] = p.ButtonSecondaryBorder;
        resources["ButtonSecondaryHoverBrush"] = p.ButtonSecondaryHover;
        resources["ButtonSecondaryPressedBrush"] = p.ButtonSecondaryPressed;
        resources["AccentBrush"] = p.Accent;
        resources["AccentBorderBrush"] = p.AccentBorder;
        resources["AccentHoverBrush"] = p.AccentHover;
        resources["AccentPressedBrush"] = p.AccentPressed;
        resources["ButtonPrimaryForegroundBrush"] = p.ButtonPrimaryForeground;
        resources["ErrorForegroundBrush"] = p.ErrorForeground;
        resources["SegmentBackgroundBrush"] = p.SegmentBackground;
    }

    private static SolidColorBrush Solid(uint argb)
    {
        var color = Color.FromArgb(
            (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush Gradient(uint top, uint bottom)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops = new GradientStopCollection
            {
                new GradientStop(Color.FromArgb((byte)(top >> 24), (byte)(top >> 16), (byte)(top >> 8), (byte)top), 0),
                new GradientStop(Color.FromArgb((byte)(bottom >> 24), (byte)(bottom >> 16), (byte)(bottom >> 8), (byte)bottom), 1),
            },
        };
        brush.Freeze();
        return brush;
    }

    private static ThemePalette CreateDark() => new()
    {
        // Frosted overlay: dark translucent tint over the blurred backdrop.
        OverlayFallback = Solid(0xF0141518),
        OverlayTint = Gradient(0xA6121317, 0xB8111216),
        OverlayBorder = Solid(0x38FFFFFF),
        RowAppName = Solid(0xFFA6A7AD),
        RowTitle = Solid(0xFFF4F4F5),
        RowSelectedBackground = Solid(0xFF3D9A43),
        RowSelectedAppName = Solid(0xFFD7EBD9),
        RowSelectedTitle = Solid(0xFFFFFFFF),

        // Settings window
        WindowBackground = Solid(0xFF1B1C20),
        TextPrimary = Solid(0xFFF4F4F5),
        TextSecondary = Solid(0xFF9B9DA5),
        TextMuted = Solid(0xFF8B8D95),
        HotkeyBoxBackground = Solid(0xFF25272C),
        HotkeyBoxBorder = Solid(0xFF3A3D45),
        HotkeyBoxFocusBorder = Solid(0xFF62BE68),
        ButtonForeground = Solid(0xFFE9E9EC),
        ButtonSecondaryBackground = Solid(0xFF2A2D33),
        ButtonSecondaryBorder = Solid(0xFF41454E),
        ButtonSecondaryHover = Solid(0xFF353943),
        ButtonSecondaryPressed = Solid(0xFF23262B),
        Accent = Solid(0xFF3D9A43),
        AccentBorder = Solid(0xFF4BA952),
        AccentHover = Solid(0xFF48AC50),
        AccentPressed = Solid(0xFF338339),
        ButtonPrimaryForeground = Solid(0xFFFFFFFF),
        ErrorForeground = Solid(0xFFFF8A80),
        SegmentBackground = Solid(0xFF2A2D33),
    };

    private static ThemePalette CreateLight() => new()
    {
        // Frosted overlay: light translucent tint over the blurred backdrop, dark text.
        OverlayFallback = Solid(0xF5F7FA),
        OverlayTint = Gradient(0xB8FFFFFF, 0xD1FFFFFF),
        OverlayBorder = Solid(0x33000000),
        RowAppName = Solid(0xFF5F6672),
        RowTitle = Solid(0xFF1B1E23),
        RowSelectedBackground = Solid(0xFF2F8F3E),
        RowSelectedAppName = Solid(0xFFE3F5E6),
        RowSelectedTitle = Solid(0xFFFFFFFF),

        // Settings window
        WindowBackground = Solid(0xFFF5F6F8),
        TextPrimary = Solid(0xFF1C1F24),
        TextSecondary = Solid(0xFF5A6270),
        TextMuted = Solid(0xFF6B7280),
        HotkeyBoxBackground = Solid(0xFFFFFFFF),
        HotkeyBoxBorder = Solid(0xFFD0D5DD),
        HotkeyBoxFocusBorder = Solid(0xFF2F9E44),
        ButtonForeground = Solid(0xFF1F2937),
        ButtonSecondaryBackground = Solid(0xFFFFFFFF),
        ButtonSecondaryBorder = Solid(0xFFD0D5DD),
        ButtonSecondaryHover = Solid(0xFFF1F3F5),
        ButtonSecondaryPressed = Solid(0xFFE5E7EB),
        Accent = Solid(0xFF2F9E44),
        AccentBorder = Solid(0xFF2F9E44),
        AccentHover = Solid(0xFF37A84D),
        AccentPressed = Solid(0xFF257A36),
        ButtonPrimaryForeground = Solid(0xFFFFFFFF),
        ErrorForeground = Solid(0xFFC0392B),
        SegmentBackground = Solid(0xFFFFFFFF),
    };
}
