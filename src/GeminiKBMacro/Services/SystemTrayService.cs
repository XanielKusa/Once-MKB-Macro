using System.Diagnostics;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace GeminiKBMacro.Services;

/// <summary>
/// Manages the Windows system tray NotifyIcon and context menu so the app can run
/// unobtrusively in the background while keeping quick Start/Stop/Restore controls accessible.
/// </summary>
public sealed class SystemTrayService : IDisposable
{
    private const int MaxNotifyIconTextLength = 63;

    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _contextMenu;
    private readonly WinForms.ToolStripMenuItem _showMenuItem;
    private readonly WinForms.ToolStripMenuItem _toggleMenuItem;
    private readonly WinForms.ToolStripMenuItem _emergencyStopMenuItem;
    private readonly Drawing.Icon? _ownedIcon;
    private bool _disposed;

    public event Action? RestoreRequested;
    public event Action? ToggleStartStopRequested;
    public event Action? EmergencyStopRequested;
    public event Action? ExitRequested;

    public SystemTrayService()
    {
        _ownedIcon = LoadTrayIcon();

        _showMenuItem = new WinForms.ToolStripMenuItem("Show Gemini MKB Macro")
        {
            Font = new Drawing.Font("Segoe UI", 9f, Drawing.FontStyle.Bold)
        };
        _showMenuItem.Click += (_, _) => RestoreRequested?.Invoke();

        _toggleMenuItem = new WinForms.ToolStripMenuItem("Start (F6)");
        _toggleMenuItem.Click += (_, _) => ToggleStartStopRequested?.Invoke();

        _emergencyStopMenuItem = new WinForms.ToolStripMenuItem("Emergency Stop (F8)");
        _emergencyStopMenuItem.Click += (_, _) => EmergencyStopRequested?.Invoke();

        var exitMenuItem = new WinForms.ToolStripMenuItem("Exit");
        exitMenuItem.Click += (_, _) => ExitRequested?.Invoke();

        _contextMenu = new WinForms.ContextMenuStrip();
        _contextMenu.Items.Add(_showMenuItem);
        _contextMenu.Items.Add(new WinForms.ToolStripSeparator());
        _contextMenu.Items.Add(_toggleMenuItem);
        _contextMenu.Items.Add(_emergencyStopMenuItem);
        _contextMenu.Items.Add(new WinForms.ToolStripSeparator());
        _contextMenu.Items.Add(exitMenuItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _ownedIcon ?? Drawing.SystemIcons.Application,
            Text = "Gemini MKB Macro — STOPPED",
            Visible = true,
            ContextMenuStrip = _contextMenu
        };

        _notifyIcon.MouseClick += OnNotifyIconMouseClick;
        _notifyIcon.DoubleClick += (_, _) => RestoreRequested?.Invoke();
    }

    public void UpdateStatus(string statusLabel, string toggleLabel, string emergencyHotkeyDisplay)
    {
        if (_disposed)
        {
            return;
        }

        var tooltip = $"Gemini MKB Macro — {statusLabel}";
        if (tooltip.Length > MaxNotifyIconTextLength)
        {
            tooltip = tooltip[..MaxNotifyIconTextLength];
        }

        _notifyIcon.Text = tooltip;
        _toggleMenuItem.Text = toggleLabel;
        _emergencyStopMenuItem.Text = $"Emergency Stop ({emergencyHotkeyDisplay})";
    }

    private void OnNotifyIconMouseClick(object? sender, WinForms.MouseEventArgs e)
    {
        if (e.Button == WinForms.MouseButtons.Left)
        {
            RestoreRequested?.Invoke();
        }
    }

    private static Drawing.Icon? LoadTrayIcon()
    {
        try
        {
            var packUri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(packUri);
            if (streamInfo?.Stream is not null)
            {
                using (streamInfo.Stream)
                {
                    return new Drawing.Icon(streamInfo.Stream);
                }
            }
        }
        catch
        {
            // Fall back to executable icon if pack resource stream is unavailable.
        }

        try
        {
            var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                return Drawing.Icon.ExtractAssociatedIcon(exePath);
            }
        }
        catch
        {
            // Fall back to SystemIcons.Application.
        }

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.MouseClick -= OnNotifyIconMouseClick;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _contextMenu.Dispose();
        _ownedIcon?.Dispose();
    }
}
