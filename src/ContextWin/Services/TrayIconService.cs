using System.Drawing;
using System.Windows.Forms;

namespace ContextWin.Services;

/// <summary>System-tray icon with a "设置…" / "退出" menu.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly bool _ownsIcon;
    private bool _disposed;

    public TrayIconService(Action onSettings, Action onExit)
    {
        Icon? icon = null;
        try
        {
            string? processPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(processPath))
            {
                icon = Icon.ExtractAssociatedIcon(processPath);
            }
        }
        catch
        {
            icon = null;
        }

        if (icon != null)
        {
            _icon = icon;
            _ownsIcon = true;
        }
        else
        {
            _icon = SystemIcons.Application;
            _ownsIcon = false;
        }

        var menu = new ContextMenuStrip();
        var settingsItem = new ToolStripMenuItem("设置…");
        try
        {
            settingsItem.Font = new Font(settingsItem.Font, FontStyle.Bold);
        }
        catch
        {
            // keep default font
        }

        settingsItem.Click += (_, _) => onSettings();
        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => onExit();
        menu.Items.Add(settingsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "ContextWin 窗口切换器",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _notifyIcon.DoubleClick += (_, _) => onSettings();
    }

    public void ShowBalloon(string title, string text)
    {
        if (_disposed) return;
        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(5000);
        }
        catch
        {
            // ignored: tray balloons are best-effort
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
        }
        finally
        {
            if (_ownsIcon) _icon.Dispose();
        }
    }
}
