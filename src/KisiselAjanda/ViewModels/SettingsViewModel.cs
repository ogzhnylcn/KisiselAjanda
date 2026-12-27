using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using KisiselAjanda.Data;
using KisiselAjanda.Models;
using KisiselAjanda.Services;

namespace KisiselAjanda.ViewModels;

public class SettingsViewModel : ObservableObject
{
    private readonly AppPaths _paths;
    private readonly SettingsStore _settingsStore;
    private readonly BackupService _backupService;
    private readonly ISyncService _syncService;
    private readonly NotificationService _notifications;
    private readonly Action _onCloudRestored;
    private readonly UpdateService _updateService;
    private readonly Action<UpdateInfo>? _openUpdateDialogCallback;
    private readonly Action<SidebarPosition>? _onSidebarPositionChanged;
    private readonly VoiceDictationService _voiceService;

    private AppSettings _settings;
    private string _syncMessage = string.Empty;
    private bool _isSyncBusy;
    private string _updateStatusText = string.Empty;
    private bool _isCheckingUpdate;
    private UpdateInfo? _foundUpdate;
    private bool _isWhisperDownloading;
    private double _whisperDownloadPercent;
    private string _whisperActionMessage = string.Empty;
    private int _activeSettingsTab; // 0 = Genel, 1 = Ses & Yedek, 2 = Bulut & Güncelleme

    public int ActiveSettingsTab
    {
        get => _activeSettingsTab;
        set
        {
            if (SetProperty(ref _activeSettingsTab, Math.Clamp(value, 0, 2)))
            {
                OnPropertyChanged(nameof(IsGeneralTab));
                OnPropertyChanged(nameof(IsVoiceBackupTab));
                OnPropertyChanged(nameof(IsCloudUpdateTab));
            }
        }
    }

    public bool IsGeneralTab => _activeSettingsTab == 0;
    public bool IsVoiceBackupTab => _activeSettingsTab == 1;
    public bool IsCloudUpdateTab => _activeSettingsTab == 2;

    public bool IsDarkTheme => _settings.ThemeMode == AppThemeMode.Dark;
    public bool IsLightTheme => _settings.ThemeMode == AppThemeMode.Light;
    public bool IsSidebarLeft => _settings.SidebarPosition == SidebarPosition.Left;
    public bool IsSidebarRight => _settings.SidebarPosition == SidebarPosition.Right;

    public bool IsWhisperBase => _settings.WhisperModel == WhisperModelKind.Base;
    public bool IsWhisperSmall => _settings.WhisperModel == WhisperModelKind.Small;
    public bool IsCurrentWhisperModelDownloaded => _voiceService.IsModelDownloaded(_settings.WhisperModel);
    public string WhisperModelStatusText => _voiceService.GetModelStatusText(_settings.WhisperModel);

    public bool IsWhisperDownloading
    {
        get => _isWhisperDownloading;
        private set => SetProperty(ref _isWhisperDownloading, value);
    }

    public double WhisperDownloadPercent
    {
        get => _whisperDownloadPercent;
        private set => SetProperty(ref _whisperDownloadPercent, value);
    }

    public string WhisperActionMessage
    {
        get => _whisperActionMessage;
        set => SetProperty(ref _whisperActionMessage, value);
    }

    public bool StartWithWindows
    {
        get => _settings.StartWithWindows;
        set
        {
            if (_settings.StartWithWindows == value) return;
            _settings.StartWithWindows = value;
            StartupService.SetEnabled(value, _settings.StartMinimizedToTray);
            Save();
            OnPropertyChanged();
        }
    }

    public bool MinimizeToTrayOnClose
    {
        get => _settings.MinimizeToTrayOnClose;
        set { if (_settings.MinimizeToTrayOnClose != value) { _settings.MinimizeToTrayOnClose = value; Save(); OnPropertyChanged(); } }
    }

    public bool StartMinimizedToTray
    {
        get => _settings.StartMinimizedToTray;
        set
        {
            if (_settings.StartMinimizedToTray == value) return;
            _settings.StartMinimizedToTray = value;
            if (_settings.StartWithWindows) StartupService.SetEnabled(true, value);
            Save();
            OnPropertyChanged();
        }
    }

    public bool EnableNotifications
    {
        get => _settings.EnableNotifications;
        set { if (_settings.EnableNotifications != value) { _settings.EnableNotifications = value; Save(); OnPropertyChanged(); } }
    }

    public bool AutoLocalBackupEnabled
    {
        get => _settings.AutoLocalBackupEnabled;
        set { if (_settings.AutoLocalBackupEnabled != value) { _settings.AutoLocalBackupEnabled = value; Save(); OnPropertyChanged(); } }
    }

    public string GoogleClientId
    {
        get => _settings.GoogleClientId;
        set { if (_settings.GoogleClientId != value) { _settings.GoogleClientId = value; Save(); OnPropertyChanged(); } }
    }

    public string GoogleClientSecret
    {
        get => _settings.GoogleClientSecret;
        set { if (_settings.GoogleClientSecret != value) { _settings.GoogleClientSecret = value; Save(); OnPropertyChanged(); } }
    }

    public bool IsDriveConnected => _syncService.IsConnected;
    public string DriveAccountText => IsDriveConnected
        ? $"Bağlı hesap: {(string.IsNullOrWhiteSpace(_settings.GoogleAccountEmail) ? "Google Drive" : _settings.GoogleAccountEmail)}"
        : "Google Drive hesabı henüz bağlı değil (Yerel Offline Mod aktif)";

    public string LastSyncText => _settings.LastSyncAt.HasValue
        ? $"Son senkronizasyon: {_settings.LastSyncAt.Value:dd.MM.yyyy HH:mm}"
        : "Henüz bulut senkronizasyonu yapılmadı";

    public string DataDirectoryText => _paths.BaseDirectory;

    public string SyncMessage { get => _syncMessage; set => SetProperty(ref _syncMessage, value); }
    public bool IsSyncBusy { get => _isSyncBusy; set => SetProperty(ref _isSyncBusy, value); }

    public string CurrentVersionText => $"Mevcut Sürüm: v{_updateService.CurrentVersion.ToString(3)}";
    public string UpdateStatusText { get => _updateStatusText; set => SetProperty(ref _updateStatusText, value); }
    public bool IsCheckingUpdate { get => _isCheckingUpdate; set => SetProperty(ref _isCheckingUpdate, value); }
    public bool HasFoundUpdate => _foundUpdate is { IsUpdateAvailable: true };

    public ObservableCollection<BackupFileInfo> Backups { get; } = new();

    public ICommand SetGeneralTabCommand { get; }
    public ICommand SetVoiceBackupTabCommand { get; }
    public ICommand SetCloudUpdateTabCommand { get; }
    public ICommand SetDarkThemeCommand { get; }
    public ICommand SetLightThemeCommand { get; }
    public ICommand SetSidebarLeftCommand { get; }
    public ICommand SetSidebarRightCommand { get; }
    public ICommand SelectWhisperBaseCommand { get; }
    public ICommand SelectWhisperSmallCommand { get; }
    public ICommand DownloadWhisperModelCommand { get; }
    public ICommand DeleteWhisperModelCommand { get; }

    public ICommand BackupNowCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand TestNotificationCommand { get; }
    public ICommand ConnectDriveCommand { get; }
    public ICommand DisconnectDriveCommand { get; }
    public ICommand SyncDriveNowCommand { get; }
    public ICommand RestoreFromDriveCommand { get; }
    public ICommand CheckUpdatesCommand { get; }
    public ICommand InstallFoundUpdateCommand { get; }
    public ICommand OpenGitHubReleasesCommand { get; }

    public SettingsViewModel(
        AppPaths paths,
        SettingsStore settingsStore,
        BackupService backupService,
        ISyncService syncService,
        NotificationService notifications,
        Action onCloudRestored,
        UpdateService? updateService = null,
        Action<UpdateInfo>? openUpdateDialogCallback = null,
        Action<SidebarPosition>? onSidebarPositionChanged = null,
        VoiceDictationService? voiceService = null)
    {
        _paths = paths;
        _settingsStore = settingsStore;
        _backupService = backupService;
        _syncService = syncService;
        _notifications = notifications;
        _onCloudRestored = onCloudRestored;
        _updateService = updateService ?? new UpdateService();
        _openUpdateDialogCallback = openUpdateDialogCallback;
        _onSidebarPositionChanged = onSidebarPositionChanged;
        _voiceService = voiceService ?? new VoiceDictationService(paths, settingsStore);

        _settings = _settingsStore.Load();
        _settings.StartWithWindows = StartupService.IsEnabled();

        SetGeneralTabCommand = new RelayCommand(() => ActiveSettingsTab = 0);
        SetVoiceBackupTabCommand = new RelayCommand(() => ActiveSettingsTab = 1);
        SetCloudUpdateTabCommand = new RelayCommand(() => ActiveSettingsTab = 2);
        SetDarkThemeCommand = new RelayCommand(() => SetTheme(AppThemeMode.Dark));
        SetLightThemeCommand = new RelayCommand(() => SetTheme(AppThemeMode.Light));
        SetSidebarLeftCommand = new RelayCommand(() => SetSidebarPosition(SidebarPosition.Left));
        SetSidebarRightCommand = new RelayCommand(() => SetSidebarPosition(SidebarPosition.Right));
        SelectWhisperBaseCommand = new RelayCommand(() => SetWhisperModel(WhisperModelKind.Base));
        SelectWhisperSmallCommand = new RelayCommand(() => SetWhisperModel(WhisperModelKind.Small));
        DownloadWhisperModelCommand = new RelayCommand(async () => await DownloadWhisperModelAsync(), () => !IsWhisperDownloading);
        DeleteWhisperModelCommand = new RelayCommand(DeleteWhisperModel, () => !IsWhisperDownloading && IsCurrentWhisperModelDownloaded);

        BackupNowCommand = new RelayCommand(() =>
        {
            _backupService.CreateBackup("ajanda_manual");
            RefreshBackups();
            SyncMessage = "Yerel yedek başarıyla oluşturuldu ✓";
        });

        OpenDataFolderCommand = new RelayCommand(() =>
        {
            _paths.EnsureDirectories();
            Process.Start(new ProcessStartInfo(_paths.BaseDirectory) { UseShellExecute = true });
        });

        TestNotificationCommand = new RelayCommand(() =>
        {
            _notifications.Send("Kişisel Ajanda", "Windows bildirimleri sorunsuz çalışıyor! ✓");
        });

        ConnectDriveCommand = new RelayCommand(async () => await ConnectDriveAsync(), () => !IsSyncBusy);
        DisconnectDriveCommand = new RelayCommand(() =>
        {
            _syncService.Disconnect();
            _settings = _settingsStore.Load();
            NotifyDriveProps();
            SyncMessage = "Google Drive bağlantısı kesildi.";
        });
        SyncDriveNowCommand = new RelayCommand(async () => await SyncDriveNowAsync(), () => !IsSyncBusy && IsDriveConnected);
        RestoreFromDriveCommand = new RelayCommand(async () => await RestoreFromDriveAsync(), () => !IsSyncBusy && IsDriveConnected);
        CheckUpdatesCommand = new RelayCommand(async () => await CheckUpdatesAsync(), () => !IsCheckingUpdate);
        InstallFoundUpdateCommand = new RelayCommand(() =>
        {
            if (_foundUpdate != null) _openUpdateDialogCallback?.Invoke(_foundUpdate);
        }, () => HasFoundUpdate);
        OpenGitHubReleasesCommand = new RelayCommand(() =>
        {
            Process.Start(new ProcessStartInfo(UpdateService.ReleasesPageUrl) { UseShellExecute = true });
        });

        RefreshBackups();
    }

    public void SetTheme(AppThemeMode mode)
    {
        if (_settings.ThemeMode == mode) return;
        _settings.ThemeMode = mode;
        Save();
        ThemeManager.ApplyTheme(mode);
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
    }

    public void SetSidebarPosition(SidebarPosition pos)
    {
        if (_settings.SidebarPosition == pos) return;
        _settings.SidebarPosition = pos;
        Save();
        _onSidebarPositionChanged?.Invoke(pos);
        OnPropertyChanged(nameof(IsSidebarLeft));
        OnPropertyChanged(nameof(IsSidebarRight));
    }

    public void SetWhisperModel(WhisperModelKind kind)
    {
        if (_settings.WhisperModel == kind) return;
        _settings.WhisperModel = kind;
        Save();
        WhisperActionMessage = string.Empty;
        NotifyWhisperProps();
    }

    private async Task DownloadWhisperModelAsync()
    {
        IsWhisperDownloading = true;
        WhisperDownloadPercent = 0;
        WhisperActionMessage = "Model indiriliyor...";
        try
        {
            var progress = new Progress<double>(pct =>
            {
                WhisperDownloadPercent = pct;
                WhisperActionMessage = $"Model indiriliyor... %{(int)Math.Round(pct)}";
            });
            await _voiceService.DownloadModelAsync(_settings.WhisperModel, progress);
            WhisperActionMessage = "Whisper modeli hazır ✓";
        }
        catch (Exception ex)
        {
            WhisperActionMessage = $"İndirme hatası: {ex.Message}";
        }
        finally
        {
            IsWhisperDownloading = false;
            NotifyWhisperProps();
        }
    }

    private void DeleteWhisperModel()
    {
        _voiceService.DeleteModel(_settings.WhisperModel);
        WhisperActionMessage = "Seçili ses modeli silindi.";
        NotifyWhisperProps();
    }

    private void NotifyWhisperProps()
    {
        OnPropertyChanged(nameof(IsWhisperBase));
        OnPropertyChanged(nameof(IsWhisperSmall));
        OnPropertyChanged(nameof(IsCurrentWhisperModelDownloaded));
        OnPropertyChanged(nameof(WhisperModelStatusText));
    }

    private async Task CheckUpdatesAsync()
    {
        IsCheckingUpdate = true;
        UpdateStatusText = "GitHub üzerinden yeni sürüm kontrol ediliyor...";
        try
        {
            var res = await _updateService.CheckForUpdatesAsync();
            _foundUpdate = res.UpdateInfo;
            UpdateStatusText = res.Message;
            OnPropertyChanged(nameof(HasFoundUpdate));
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    private async Task ConnectDriveAsync()
    {
        IsSyncBusy = true;
        SyncMessage = "Tarayıcıda Google giriş penceresi açılıyor...";
        try
        {
            var res = await _syncService.ConnectAsync(GoogleOAuthConfig.ClientId, GoogleOAuthConfig.ClientSecret);
            _settings = _settingsStore.Load();
            SyncMessage = res.StatusMessage;
            NotifyDriveProps();

            if (res.Success && res.CloudBackupFound)
            {
                var mediaHint = res.CloudMediaCount > 0 ? $" ve {res.CloudMediaCount} görsel/PDF dosyası" : "";
                var choice = System.Windows.MessageBox.Show(
                    $"Google Drive hesabında mevcut bir yedek bulundu (veritabanı, ayarlar{mediaHint}).\n\n" +
                    "• EVET: Buluttaki yedeği bu bilgisayara geri yükle (yeni kurulum/format sonrası önerilir).\n" +
                    "• HAYIR: Bu bilgisayardaki mevcut verileri koru ve buluta yükle.",
                    "Google Drive'da Mevcut Yedek Bulundu",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (choice == MessageBoxResult.Yes)
                {
                    SyncMessage = "Buluttaki yedek (notlar, ayarlar, görseller ve PDF'ler) indiriliyor...";
                    var restoreRes = await _syncService.RestoreFromCloudAsync();
                    _settings = _settingsStore.Load();
                    SyncMessage = restoreRes.StatusMessage;
                    if (restoreRes.Success) _onCloudRestored();
                    RefreshBackups();
                }
                else
                {
                    SyncMessage = "Bu bilgisayardaki veriler Google Drive'a yedekleniyor...";
                    var syncRes = await _syncService.SyncNowAsync();
                    _settings = _settingsStore.Load();
                    SyncMessage = syncRes.StatusMessage;
                }

                NotifyAllAppearanceAndDrive();
            }
        }
        finally
        {
            IsSyncBusy = false;
        }
    }

    private async Task SyncDriveNowAsync()
    {
        IsSyncBusy = true;
        SyncMessage = "Google Drive ile senkronize ediliyor...";
        try
        {
            var res = await _syncService.SyncNowAsync();
            _settings = _settingsStore.Load();
            SyncMessage = res.StatusMessage;
            NotifyDriveProps();
        }
        finally
        {
            IsSyncBusy = false;
        }
    }

    private async Task RestoreFromDriveAsync()
    {
        var confirm = System.Windows.MessageBox.Show(
            "Google Drive'daki yedek yerel veritabanının üzerine yazılacak (mevcut yerel verinin güvenlik yedeği önce alınacaktır). Devam edilsin mi?",
            "Buluttan Geri Yükle", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        IsSyncBusy = true;
        SyncMessage = "Bulut yedeği indiriliyor...";
        try
        {
            var res = await _syncService.RestoreFromCloudAsync();
            _settings = _settingsStore.Load();
            SyncMessage = res.StatusMessage;
            if (res.Success) _onCloudRestored();
            RefreshBackups();
            NotifyAllAppearanceAndDrive();
        }
        finally
        {
            IsSyncBusy = false;
        }
    }

    private void NotifyAllAppearanceAndDrive()
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsSidebarLeft));
        OnPropertyChanged(nameof(IsSidebarRight));
        NotifyWhisperProps();
        NotifyDriveProps();
    }

    private void NotifyDriveProps()
    {
        OnPropertyChanged(nameof(IsDriveConnected));
        OnPropertyChanged(nameof(DriveAccountText));
        OnPropertyChanged(nameof(LastSyncText));
    }

    public void RefreshBackups()
    {
        Backups.Clear();
        foreach (var b in _backupService.ListBackups().Take(10))
            Backups.Add(b);
    }

    private void Save() => _settingsStore.Save(_settings);
}
