using System.Drawing;
using System.Windows.Forms;

namespace KisiselAjanda.Services;

public class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private bool _disposed;

    public event Action? RestoreRequested;
    public event Action? NewNoteRequested;
    public event Action? OpenPaymentsRequested;
    public event Action? BackupRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        _trayIcon = LoadAppIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Kişisel Ajanda",
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Kişisel Ajanda'yı Aç", null, (_, _) => RestoreRequested?.Invoke());
        menu.Items.Add("Yeni Not Oluştur", null, (_, _) => NewNoteRequested?.Invoke());
        menu.Items.Add("Ödemeler & Abonelikler", null, (_, _) => OpenPaymentsRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Yerel Yedek Al", null, (_, _) => BackupRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.DoubleClick += (_, _) => RestoreRequested?.Invoke();
        _notifyIcon.BalloonTipClicked += (_, _) => RestoreRequested?.Invoke();
    }

    public void ShowToast(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (_disposed) return;
        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.BalloonTipIcon = icon;
            _notifyIcon.ShowBalloonTip(5000);
        }
        catch { }
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var res = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/KisiselAjanda;component/Assets/app-icon.ico", UriKind.Absolute));
            if (res?.Stream != null)
            {
                using var stream = res.Stream;
                return new Icon(stream, new Size(32, 32));
            }
        }
        catch { }

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null) return extracted;
            }
        }
        catch { }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}
