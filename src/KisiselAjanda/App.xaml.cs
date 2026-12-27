using System.Threading;
using System.Windows;
using System.Windows.Media.Animation;
using KisiselAjanda.Controls;
using KisiselAjanda.Data;
using KisiselAjanda.Services;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private TrayService? _trayService;
    private SchedulerService? _scheduler;
    private VoiceDictationService? _voiceService;
    private MainWindow? _mainWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, exArgs) =>
        {
            try
            {
                var logPaths = new AppPaths();
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(logPaths.BaseDirectory, "error.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exArgs.Exception}{Environment.NewLine}{Environment.NewLine}");
            }
            catch { }
        };

        bool createdNew;
        _singleInstanceMutex = new Mutex(true, "KisiselAjanda_SingleInstance_Mutex_v1", out createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "Kişisel Ajanda zaten arka planda çalışıyor. Sistem tepsisindeki (sağ alt) simgesine çift tıklayarak açabilirsiniz.",
                "Kişisel Ajanda", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

        var paths = new AppPaths();
        var settingsStore = new SettingsStore(paths);
        var settings = settingsStore.Load();

        // Apply saved Kömür & Kâğıt Dark/Light theme before showing splash & main window
        ThemeManager.ApplyTheme(settings.ThemeMode);

        // Show sleek startup splash card
        var splash = new SplashWindow();
        splash.SetStatus(startInTray ? "Arka planda başlatılıyor..." : "Uygulama başlatılıyor...");
        splash.Show();

        var sw = System.Diagnostics.Stopwatch.StartNew();

        splash.SetStatus("Veritabanı hazırlanıyor...");
        var dbContext = new DatabaseContext(paths);
        await Task.Run(() => dbContext.Initialize());

        var repo = new AjandaRepository(dbContext);
        repo.EnsureBuiltInTemplates();
        if (!settings.HasSeededInitialData)
        {
            repo.SeedInitialDemoData();
            settings.HasSeededInitialData = true;
            settingsStore.Save(settings);
        }

        splash.SetStatus("Arayüz yükleniyor...");
        var media = new MediaService(paths);
        var backupService = new BackupService(dbContext, paths);
        _trayService = new TrayService();
        var notifications = new NotificationService(_trayService);
        var syncService = new GoogleDriveSyncService(paths, backupService, settingsStore);
        var updateService = new UpdateService();
        _voiceService = new VoiceDictationService(paths, settingsStore);

        var mainVm = new MainViewModel(paths, settingsStore, repo, media, backupService, syncService, notifications, updateService, ExitApplication, _voiceService);
        _mainWindow = new MainWindow(mainVm, settingsStore, repo);
        MainWindow = _mainWindow;

        _trayService.RestoreRequested += () => Dispatcher.Invoke(() => _mainWindow.RestoreFromTray());
        _trayService.NewNoteRequested += () => Dispatcher.Invoke(() =>
        {
            _mainWindow.RestoreFromTray();
            mainVm.CreateNewNote(null);
        });
        _trayService.OpenPaymentsRequested += () => Dispatcher.Invoke(() =>
        {
            _mainWindow.RestoreFromTray();
            mainVm.OpenPaymentsTab();
        });
        _trayService.BackupRequested += () => Dispatcher.Invoke(() =>
        {
            backupService.CreateBackup("ajanda_manual");
            notifications.Send("Kişisel Ajanda", "Yerel veritabanı yedeği alındı ✓");
        });
        _trayService.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        _scheduler = new SchedulerService(repo, settingsStore, notifications, backupService, syncService);
        _scheduler.Start();

        splash.SetStatus("Hazır ✓");

        // Ensure splash stays readable briefly (~850ms total) so it doesn't flash abruptly
        var remaining = 850 - (int)sw.ElapsedMilliseconds;
        if (remaining > 0)
            await Task.Delay(remaining);

        if (!startInTray)
        {
            _mainWindow.Show();
            _mainWindow.Activate();
        }

        await splash.FadeOutAndCloseAsync();

        // Check GitHub for newer release silently in background
        _ = Task.Run(async () =>
        {
            await Task.Delay(3500);
            await Dispatcher.InvokeAsync(async () => await mainVm.CheckForUpdatesSilentlyAsync());
        });
    }

    private void ExitApplication()
    {
        _voiceService?.Dispose();
        _scheduler?.Dispose();
        _trayService?.Dispose();
        _mainWindow?.ForceClose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _voiceService?.Dispose();
        _scheduler?.Dispose();
        _trayService?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
