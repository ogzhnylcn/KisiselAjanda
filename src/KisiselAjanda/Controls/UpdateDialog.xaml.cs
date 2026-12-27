using System.Diagnostics;
using System.Windows;
using KisiselAjanda.Services;

namespace KisiselAjanda.Controls;

public partial class UpdateDialog : Window
{
    private readonly UpdateService _updateService;
    private readonly UpdateInfo _info;
    private readonly Action _exitForUpdateCallback;
    private CancellationTokenSource? _downloadCts;

    public UpdateDialog(UpdateService updateService, UpdateInfo info, Action exitForUpdateCallback)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowMaximizeHelper.ApplyDwmTheme(this, ThemeManager.IsDark);
        _updateService = updateService;
        _info = info;
        _exitForUpdateCallback = exitForUpdateCallback;

        var sizeSuffix = string.IsNullOrEmpty(info.FormattedSize) ? "" : $"  •  {info.FormattedSize}";
        VersionLineText.Text = $"v{info.CurrentVersion.ToString(3)}  →  v{info.LatestVersion.ToString(3)}{sizeSuffix}";
        ReleaseNotesText.Text = info.ReleaseNotes;

        if (string.IsNullOrWhiteSpace(info.InstallerDownloadUrl))
        {
            UpdateBtn.Content = "GitHub'dan İndir";
        }
    }

    private async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_info.InstallerDownloadUrl))
        {
            Process.Start(new ProcessStartInfo(_info.ReleasePageUrl) { UseShellExecute = true });
            Close();
            return;
        }

        UpdateBtn.IsEnabled = false;
        LaterBtn.Content = "İptal";
        ErrorText.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;

        _downloadCts = new CancellationTokenSource();
        var progress = new Progress<(double Percent, long DownloadedBytes, long TotalBytes)>(p =>
        {
            PercentText.Text = $"{p.Percent:0}%";
            double dlMb = p.DownloadedBytes / (1024.0 * 1024.0);
            double totMb = p.TotalBytes / (1024.0 * 1024.0);
            DownloadStatusText.Text = p.TotalBytes > 0
                ? $"İndiriliyor... {dlMb:0.1} / {totMb:0.1} MB"
                : $"İndiriliyor... {dlMb:0.1} MB";
            double maxTrackWidth = 436.0;
            ProgressFill.Width = Math.Max(0, maxTrackWidth * (p.Percent / 100.0));
        });

        try
        {
            var installerPath = await _updateService.DownloadInstallerAsync(_info, progress, _downloadCts.Token);
            DownloadStatusText.Text = "Kurulum başlatılıyor, uygulama yeniden açılacak...";
            PercentText.Text = "100%";
            ProgressFill.Width = 436.0;

            await Task.Delay(400);
            UpdateService.LaunchSilentInstaller(installerPath);
            _exitForUpdateCallback();
        }
        catch (OperationCanceledException)
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            UpdateBtn.IsEnabled = true;
            LaterBtn.Content = "Daha Sonra";
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"İndirme sırasında hata oluştu: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            UpdateBtn.IsEnabled = true;
            LaterBtn.Content = "Kapat";
        }
    }

    private void OpenGitHub_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo(_info.ReleasePageUrl) { UseShellExecute = true });
    }

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Cancel();
        Close();
    }
}
