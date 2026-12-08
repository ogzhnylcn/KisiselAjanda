using System.Windows.Threading;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.Services;

public class SchedulerService : IDisposable
{
    private readonly AjandaRepository _repo;
    private readonly SettingsStore _settingsStore;
    private readonly NotificationService _notifications;
    private readonly BackupService _backupService;
    private readonly ISyncService _syncService;
    private readonly DispatcherTimer _timer;
    private DateTime _lastAutoSyncUtc = DateTime.MinValue;

    public SchedulerService(
        AjandaRepository repo,
        SettingsStore settingsStore,
        NotificationService notifications,
        BackupService backupService,
        ISyncService syncService)
    {
        _repo = repo;
        _settingsStore = settingsStore;
        _notifications = notifications;
        _backupService = backupService;
        _syncService = syncService;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _timer.Tick += async (_, _) => await RunCycleAsync();
    }

    public void Start()
    {
        _timer.Start();
        _ = RunCycleAsync();
    }

    public async Task RunCycleAsync()
    {
        var settings = _settingsStore.Load();

        // 1. Purge trash older than 30 days
        _repo.PurgeExpiredTrash(AjandaRepository.TrashRetentionDays);

        // 2. Daily local backup
        if (settings.AutoLocalBackupEnabled)
        {
            _backupService.EnsureDailyBackup(settings.LocalBackupRetentionDays);
        }

        // 3. Notifications
        if (settings.EnableNotifications)
        {
            CheckPaymentReminders(settings);
            CheckMaintenanceReminders();
            CheckDeferredReminders();
        }

        // 4. Auto Google Drive Sync
        if (settings.GoogleDriveEnabled && _syncService.IsConnected)
        {
            var interval = Math.Max(2, settings.AutoSyncIntervalMinutes);
            if ((DateTime.UtcNow - _lastAutoSyncUtc).TotalMinutes >= interval)
            {
                _lastAutoSyncUtc = DateTime.UtcNow;
                await _syncService.SyncNowAsync();
            }
        }
    }

    private void CheckPaymentReminders(AppSettings settings)
    {
        var payments = _repo.GetAllPayments().Where(p => !p.IsPaid);
        foreach (var p in payments)
        {
            var threshold = Math.Max(0, p.NotifyDaysBefore > 0 ? p.NotifyDaysBefore : settings.PaymentReminderDaysBefore);
            if (p.DaysUntilDue <= threshold)
            {
                var key = $"pay:{p.Id}";
                if (!_repo.HasNotificationBeenSentToday(key))
                {
                    _notifications.Send(
                        "Yaklaşan Ödeme Hatırlatması",
                        $"{p.Title} — {p.FormattedAmount} ({p.DaysRemainingText})",
                        isWarning: p.DaysUntilDue <= 1);
                    _repo.MarkNotificationSentToday(key);
                }
            }
        }
    }

    private void CheckMaintenanceReminders()
    {
        var dueItems = _repo.GetMaintenanceDueItems();
        foreach (var m in dueItems)
        {
            var key = $"maint:{m.Id}";
            if (!_repo.HasNotificationBeenSentToday(key))
            {
                _notifications.Send(
                    "Proje Bakım Kontrolü Zamanı",
                    $"\"{m.Title}\" için periyodik güncelleme kontrolü geldi.",
                    isWarning: false);
                _repo.MarkNotificationSentToday(key);
            }
        }
    }

    private void CheckDeferredReminders()
    {
        var deferred = _repo.GetAllNotes()
            .Where(n => n.Status == ItemStatus.Deferred && n.DueDate.HasValue && n.DueDate.Value.Date <= DateTime.Today);
        foreach (var n in deferred)
        {
            var key = $"defer:{n.Id}";
            if (!_repo.HasNotificationBeenSentToday(key))
            {
                _notifications.Send(
                    "Ertelenen Görev Zamanı Geldi",
                    $"\"{n.Title}\" için belirlediğin tarih bugün ({n.DueDate:dd.MM.yyyy}).");
                _repo.MarkNotificationSentToday(key);
            }
        }
    }

    public void Dispose()
    {
        _timer.Stop();
    }
}
