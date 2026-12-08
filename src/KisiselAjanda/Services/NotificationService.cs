using System.Windows.Forms;

namespace KisiselAjanda.Services;

public class NotificationService
{
    private readonly TrayService? _tray;

    public NotificationService(TrayService? tray = null)
    {
        _tray = tray;
    }

    public void Send(string title, string message, bool isWarning = false)
    {
        _tray?.ShowToast(title, message, isWarning ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }
}
