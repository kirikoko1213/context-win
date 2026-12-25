using System.Windows.Media;

namespace ContextWin.Models;

/// <summary>A native top-level window found by enumeration.</summary>
public sealed class WindowInfo
{
    public IntPtr Handle { get; init; }
    public string Title { get; init; } = string.Empty;
    public uint ProcessId { get; init; }
    public string ClassName { get; init; } = string.Empty;
}

/// <summary>Identity + presentation data of the program that owns a window.</summary>
public sealed class AppInfo
{
    /// <summary>Grouping key: "aumid:..." for AppUserModelId apps, "exe:..." otherwise.</summary>
    public string Identity { get; init; } = string.Empty;
    public string AppName { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }
}

/// <summary>One row in the switcher list.</summary>
public sealed class SwitchItem
{
    public IntPtr Handle { get; init; }
    public string Title { get; init; } = string.Empty;
    public string AppName { get; init; } = string.Empty;
    public string Identity { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }

    public static SwitchItem From(WindowInfo window, AppInfo app) => new()
    {
        Handle = window.Handle,
        Title = window.Title,
        AppName = app.AppName,
        Identity = app.Identity,
        Icon = app.Icon,
    };
}
