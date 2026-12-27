using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KisiselAjanda.Controls;
using KisiselAjanda.Data;
using KisiselAjanda.Models;
using KisiselAjanda.Services;

namespace KisiselAjanda.ViewModels;

public class MainViewModel : ObservableObject
{
    private static readonly CultureInfo TrCulture = new("tr-TR");
    private static readonly StringComparer TrComparer = StringComparer.Create(TrCulture, ignoreCase: true);

    private readonly AppPaths _paths;
    private readonly SettingsStore _settingsStore;
    private readonly AjandaRepository _repo;
    private readonly MediaService _media;
    private readonly BackupService _backupService;
    private readonly GoogleDriveSyncService _syncService;
    private readonly NotificationService _notifications;
    private readonly UpdateService _updateService;
    private readonly VoiceDictationService _voiceService;
    private readonly Action? _exitForUpdateCallback;

    public const string UncategorizedVirtualId = "__uncategorized__";

    private readonly Stack<ClosedTabRecord> _closedTabs = new();
    private readonly HashSet<string> _expandedCategoryIds = new();
    private readonly DispatcherTimer _clockTimer;
    private bool _wasTreeFiltered;

    private TabItemViewModel? _selectedTab;
    private bool _isSidebarVisible = true;
    private SidebarPosition _sidebarPosition = SidebarPosition.Left;
    private string _sidebarSearchQuery = string.Empty;
    private bool _isSidebarSearchEmptyResult;
    private int _trashCount;
    private string _saveStatusText = "Kaydedildi ✓";
    private string _syncStatusText = "Google Drive Bağlı Değil";
    private string _storageModeText = "SQLite Yerel Mod";
    private string _currentDateText = DateTime.Now.ToString("dd.MM.yyyy");
    private string _currentTimeText = DateTime.Now.ToString("HH:mm");
    private UpdateInfo? _availableUpdate;

    public DashboardViewModel DashboardVm { get; }
    public ObservableCollection<TabItemViewModel> Tabs { get; } = new();
    public ObservableCollection<TreeNodeViewModel> CategoryTree { get; } = new();
    public ObservableCollection<PinnedShortcutViewModel> PinnedItems { get; } = new();

    public TabItemViewModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (_selectedTab == value) return;
            if (_selectedTab != null) _selectedTab.IsActive = false;
            _selectedTab = value;
            if (_selectedTab != null) _selectedTab.IsActive = true;
            OnPropertyChanged();
        }
    }

    public bool IsSidebarVisible
    {
        get => _isSidebarVisible;
        set
        {
            if (SetProperty(ref _isSidebarVisible, value))
            {
                var s = _settingsStore.Load();
                s.SidebarVisible = value;
                _settingsStore.Save(s);
            }
        }
    }

    public SidebarPosition SidebarPosition
    {
        get => _sidebarPosition;
        set
        {
            if (SetProperty(ref _sidebarPosition, value))
            {
                var s = _settingsStore.Load();
                s.SidebarPosition = value;
                _settingsStore.Save(s);
            }
        }
    }

    public string SidebarSearchQuery
    {
        get => _sidebarSearchQuery;
        set
        {
            if (SetProperty(ref _sidebarSearchQuery, value ?? string.Empty))
                RebuildTree();
        }
    }

    public bool IsSidebarSearchEmptyResult
    {
        get => _isSidebarSearchEmptyResult;
        private set => SetProperty(ref _isSidebarSearchEmptyResult, value);
    }

    public int TrashCount { get => _trashCount; set => SetProperty(ref _trashCount, value); }
    public string SaveStatusText { get => _saveStatusText; set => SetProperty(ref _saveStatusText, value); }
    public string SyncStatusText { get => _syncStatusText; set => SetProperty(ref _syncStatusText, value); }
    public string StorageModeText { get => _storageModeText; set => SetProperty(ref _storageModeText, value); }
    public string CurrentDateText { get => _currentDateText; set => SetProperty(ref _currentDateText, value); }
    public string CurrentTimeText { get => _currentTimeText; set => SetProperty(ref _currentTimeText, value); }

    public UpdateInfo? AvailableUpdate
    {
        get => _availableUpdate;
        set
        {
            if (SetProperty(ref _availableUpdate, value))
            {
                OnPropertyChanged(nameof(HasAvailableUpdate));
                OnPropertyChanged(nameof(UpdateBadgeText));
            }
        }
    }

    public bool HasAvailableUpdate => AvailableUpdate is { IsUpdateAvailable: true };
    public string UpdateBadgeText => HasAvailableUpdate
        ? $"⬆ Yeni güncelleme mevcut (v{AvailableUpdate!.LatestVersion.ToString(3)})"
        : string.Empty;

    // Commands
    public ICommand ToggleSidebarCommand { get; }
    public ICommand CloseTabCommand { get; }
    public ICommand CloseActiveTabCommand { get; }
    public ICommand ReopenClosedTabCommand { get; }
    public ICommand NewNoteCommand { get; }
    public ICommand NewCategoryCommand { get; }
    public ICommand CollapseAllTreeCommand { get; }
    public ICommand ClearSidebarSearchCommand { get; }
    public ICommand OpenPaymentsTabCommand { get; }
    public ICommand OpenTrashTabCommand { get; }
    public ICommand OpenSettingsTabCommand { get; }
    public ICommand OpenPinnedItemCommand { get; }
    public ICommand OpenUpdateDialogCommand { get; }

    public Func<Window?>? GetOwnerWindow { get; set; }

    public MainViewModel(
        AppPaths paths,
        SettingsStore settingsStore,
        AjandaRepository repo,
        MediaService media,
        BackupService backupService,
        GoogleDriveSyncService syncService,
        NotificationService notifications,
        UpdateService? updateService = null,
        Action? exitForUpdateCallback = null,
        VoiceDictationService? voiceService = null)
    {
        _paths = paths;
        _settingsStore = settingsStore;
        _repo = repo;
        _media = media;
        _backupService = backupService;
        _syncService = syncService;
        _notifications = notifications;
        _updateService = updateService ?? new UpdateService();
        _voiceService = voiceService ?? new VoiceDictationService(paths, settingsStore);
        _exitForUpdateCallback = exitForUpdateCallback;

        var settings = _settingsStore.Load();
        _isSidebarVisible = settings.SidebarVisible;
        _sidebarPosition = settings.SidebarPosition;
        _syncStatusText = _syncService.StatusText;

        _syncService.SyncStatusChanged += msg =>
            System.Windows.Application.Current?.Dispatcher.Invoke(() => SyncStatusText = msg);

        DashboardVm = new DashboardViewModel(
            _repo,
            OpenItem,
            OpenPaymentsTab,
            () => ShowPaymentDialog(null),
            _settingsStore);

        var dashTab = new TabItemViewModel
        {
            TabKey = "dashboard",
            Kind = TabKind.Dashboard,
            Title = "Dashboard",
            IconKey = "home",
            ColorHex = "#D97757",
            IsPinnedTab = true,
            Content = DashboardVm
        };
        Tabs.Add(dashTab);
        SelectedTab = dashTab;

        // Commands
        ToggleSidebarCommand = new RelayCommand(() => IsSidebarVisible = !IsSidebarVisible);
        CloseTabCommand = new RelayCommand<TabItemViewModel>(CloseTab);
        CloseActiveTabCommand = new RelayCommand(() => { if (SelectedTab != null) CloseTab(SelectedTab); });
        ReopenClosedTabCommand = new RelayCommand(ReopenLastClosedTab);
        NewNoteCommand = new RelayCommand(() => CreateNewNote(null));
        NewCategoryCommand = new RelayCommand(() => ShowCategoryDialog(null));
        CollapseAllTreeCommand = new RelayCommand(() =>
        {
            _expandedCategoryIds.Clear();
            RebuildTree();
        });
        ClearSidebarSearchCommand = new RelayCommand(() => SidebarSearchQuery = string.Empty);
        OpenPaymentsTabCommand = new RelayCommand(OpenPaymentsTab);
        OpenTrashTabCommand = new RelayCommand(OpenTrashTab);
        OpenSettingsTabCommand = new RelayCommand(OpenSettingsTab);
        OpenPinnedItemCommand = new RelayCommand<PinnedShortcutViewModel>(p =>
        {
            if (p != null) OpenItem(p.Id, p.IsCategory);
        });
        OpenUpdateDialogCommand = new RelayCommand(ShowUpdateDialog);

        _repo.DataChanged += OnRepositoryDataChanged;

        // Expand top-level categories and Uncategorized group by default on startup
        _expandedCategoryIds.Add(UncategorizedVirtualId);
        foreach (var rootCat in _repo.GetAllCategories().Where(c => c.ParentId == null))
            _expandedCategoryIds.Add(rootCat.Id);

        RebuildAllViews();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            CurrentDateText = now.ToString("dd.MM.yyyy");
            CurrentTimeText = now.ToString("HH:mm");
        };
        _clockTimer.Start();
    }

    private void OnRepositoryDataChanged()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(RebuildAllViews);
            return;
        }
        RebuildAllViews();
    }

    public void RebuildAllViews()
    {
        RebuildTree();
        DashboardVm.Refresh();
        TrashCount = _repo.GetTrashCount();

        // Refresh open special tabs
        foreach (var tab in Tabs.ToList())
        {
            switch (tab.Content)
            {
                case CategoryViewModel cvm:
                    cvm.Refresh();
                    tab.Title = cvm.Name;
                    tab.IconKey = cvm.IconKey;
                    tab.ColorHex = cvm.ColorHex;
                    break;
                case NoteEditorViewModel nvm:
                    nvm.RefreshMetadataFromDb();
                    tab.IconKey = nvm.IconKey;
                    tab.ColorHex = nvm.ColorHex;
                    break;
                case PaymentsViewModel pvm:
                    pvm.Refresh();
                    break;
                case TrashViewModel tvm:
                    tvm.Refresh();
                    break;
            }
        }
    }

    #region Tree Building, Turkish A-Z Sorting & Live Inline Search

    public void RebuildTree()
    {
        // Only save user's manual expand/collapse state when tree was NOT filtered by search
        if (!_wasTreeFiltered)
        {
            void CollectExpanded(IEnumerable<TreeNodeViewModel> nodes)
            {
                foreach (var n in nodes)
                {
                    if (n.IsCategory)
                    {
                        if (n.IsExpanded) _expandedCategoryIds.Add(n.Id);
                        else _expandedCategoryIds.Remove(n.Id);
                        CollectExpanded(n.Children);
                    }
                }
            }
            CollectExpanded(CategoryTree);
        }

        var categories = _repo.GetAllCategories();
        var notes = _repo.GetAllNotes();

        // Pinned sidebar list (categories A-Z, then notes A-Z)
        PinnedItems.Clear();
        foreach (var c in categories.Where(x => x.IsPinned).OrderBy(x => x.Name, TrComparer))
        {
            PinnedItems.Add(new PinnedShortcutViewModel
            {
                Id = c.Id, IsCategory = true, Title = c.Name,
                IconKey = c.IconKey, ColorHex = c.ColorHex, Status = c.Status
            });
        }
        foreach (var n in notes.Where(x => x.IsPinned).OrderBy(x => GetNoteDisplayTitle(x), TrComparer))
        {
            PinnedItems.Add(new PinnedShortcutViewModel
            {
                Id = n.Id, IsCategory = false, Title = GetNoteDisplayTitle(n),
                IconKey = n.IconKey, ColorHex = n.ColorHex, Status = n.Status
            });
        }

        var catsByParent = categories
            .GroupBy(c => c.ParentId ?? string.Empty)
            .ToDictionary(g => g.Key, g => g.ToList());
        var notesByCat = notes
            .GroupBy(n => n.CategoryId ?? string.Empty)
            .ToDictionary(g => g.Key, g => g.ToList());

        static string GetNoteDisplayTitle(NoteItem n) =>
            string.IsNullOrWhiteSpace(n.Title) ? "Başlıksız Not" : n.Title;

        IEnumerable<CategoryItem> OrderCats(IEnumerable<CategoryItem> list)
            => list.OrderBy(c => c.Name, TrComparer);

        IEnumerable<NoteItem> OrderNotes(IEnumerable<NoteItem> list)
            => list.OrderBy(n => GetNoteDisplayTitle(n), TrComparer);

        var query = SidebarSearchQuery.Trim();
        bool isFiltering = !string.IsNullOrEmpty(query);
        _wasTreeFiltered = isFiltering;

        bool Matches(string? text)
            => !string.IsNullOrEmpty(text) &&
               TrCulture.CompareInfo.IndexOf(text, query, CompareOptions.IgnoreCase) >= 0;

        TreeNodeViewModel? BuildCatNode(CategoryItem c, int depth, bool forceIncludeAll)
        {
            bool selfMatched = !isFiltering || forceIncludeAll || Matches(c.Name);
            var matchedSubNodes = new List<TreeNodeViewModel>();
            var matchedNotes = new List<NoteItem>();

            if (catsByParent.TryGetValue(c.Id, out var subCats))
            {
                foreach (var sc in OrderCats(subCats))
                {
                    var childNode = BuildCatNode(sc, depth + 1, forceIncludeAll: isFiltering && selfMatched);
                    if (childNode != null)
                        matchedSubNodes.Add(childNode);
                }
            }

            if (notesByCat.TryGetValue(c.Id, out var catNotes))
            {
                foreach (var n in OrderNotes(catNotes))
                {
                    if (!isFiltering || selfMatched || Matches(GetNoteDisplayTitle(n)))
                        matchedNotes.Add(n);
                }
            }

            if (isFiltering && !selfMatched && matchedSubNodes.Count == 0 && matchedNotes.Count == 0)
                return null;

            var node = new TreeNodeViewModel
            {
                Id = c.Id,
                ParentId = c.ParentId,
                IsCategory = true,
                Depth = depth,
                Title = c.Name,
                IconKey = c.IconKey,
                ColorHex = c.ColorHex,
                Status = c.Status,
                IsPinned = c.IsPinned,
                IsExpanded = isFiltering
                    ? (matchedSubNodes.Count > 0 || matchedNotes.Count > 0)
                    : _expandedCategoryIds.Contains(c.Id),
                HasMaintenanceDue = c.IsMaintenanceDue,
                SubCategoryCount = matchedSubNodes.Count,
                NoteCount = matchedNotes.Count
            };

            // Always subcategories A-Z on top, then notes A-Z below
            foreach (var sn in matchedSubNodes)
                node.Children.Add(sn);

            foreach (var n in matchedNotes)
            {
                node.Children.Add(new TreeNodeViewModel
                {
                    Id = n.Id,
                    ParentId = c.Id,
                    IsCategory = false,
                    Depth = depth + 1,
                    Title = GetNoteDisplayTitle(n),
                    IconKey = n.IconKey,
                    ColorHex = n.ColorHex,
                    Status = n.Status,
                    IsPinned = n.IsPinned,
                    IsTask = n.IsTask,
                    IsTaskCompleted = n.IsTaskCompleted,
                    HasMaintenanceDue = n.IsMaintenanceDue
                });
            }

            return node;
        }

        CategoryTree.Clear();
        if (catsByParent.TryGetValue(string.Empty, out var rootCats))
        {
            foreach (var rc in OrderCats(rootCats))
            {
                var node = BuildCatNode(rc, 1, forceIncludeAll: false);
                if (node != null) CategoryTree.Add(node);
            }
        }

        // Uncategorized notes grouped at the BOTTOM of the category tree (sorted A-Z)
        if (notesByCat.TryGetValue(string.Empty, out var rootNotes) && rootNotes.Count > 0)
        {
            bool groupTitleMatched = !isFiltering || Matches("Kategorize Edilmemiş");
            var visibleRootNotes = OrderNotes(rootNotes)
                .Where(n => groupTitleMatched || Matches(GetNoteDisplayTitle(n)))
                .ToList();

            if (visibleRootNotes.Count > 0)
            {
                var uncatGroup = new TreeNodeViewModel
                {
                    Id = UncategorizedVirtualId,
                    ParentId = null,
                    IsCategory = true,
                    IsVirtualGroup = true,
                    Depth = 1,
                    Title = "Kategorize Edilmemiş",
                    IconKey = "package",
                    ColorHex = "#95948E",
                    IsExpanded = isFiltering || _expandedCategoryIds.Contains(UncategorizedVirtualId),
                    NoteCount = visibleRootNotes.Count
                };

                foreach (var n in visibleRootNotes)
                {
                    uncatGroup.Children.Add(new TreeNodeViewModel
                    {
                        Id = n.Id,
                        ParentId = null,
                        IsCategory = false,
                        Depth = 2,
                        Title = GetNoteDisplayTitle(n),
                        IconKey = n.IconKey,
                        ColorHex = n.ColorHex,
                        Status = n.Status,
                        IsPinned = n.IsPinned,
                        IsTask = n.IsTask,
                        IsTaskCompleted = n.IsTaskCompleted,
                        HasMaintenanceDue = n.IsMaintenanceDue
                    });
                }

                CategoryTree.Add(uncatGroup);
            }
        }

        IsSidebarSearchEmptyResult = isFiltering && CategoryTree.Count == 0;
    }

    public void HandleTreeDrop(TreeNodeViewModel dragged, TreeNodeViewModel? target)
    {
        if (dragged.IsVirtualGroup) return;

        try
        {
            string? targetCategoryId = null;
            if (target != null && !target.IsVirtualGroup)
            {
                targetCategoryId = target.IsCategory ? target.Id : target.ParentId;
            }

            if (dragged.IsCategory)
            {
                if (dragged.Id == targetCategoryId || dragged.ParentId == targetCategoryId) return;
                _repo.MoveCategory(dragged.Id, targetCategoryId);
                if (targetCategoryId != null) _expandedCategoryIds.Add(targetCategoryId);
                SaveStatusText = "Kategori taşındı ✓";
            }
            else
            {
                if (dragged.ParentId == targetCategoryId) return;
                _repo.MoveNote(dragged.Id, targetCategoryId);
                if (targetCategoryId != null) _expandedCategoryIds.Add(targetCategoryId);
                else _expandedCategoryIds.Add(UncategorizedVirtualId);
                SaveStatusText = "Not taşındı ✓";
            }
        }
        catch (InvalidOperationException ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "Taşıma Sınırı", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    #endregion

    #region Tab Management (Chrome Style)

    public void OpenItem(string id, bool isCategory)
    {
        if (isCategory) OpenCategoryTab(id);
        else OpenNoteTab(id);
    }

    public void OpenNoteTab(string noteId)
    {
        var key = $"note:{noteId}";
        var existing = Tabs.FirstOrDefault(t => t.TabKey == key);
        if (existing != null)
        {
            SelectedTab = existing;
            return;
        }

        var note = _repo.GetNoteById(noteId, includeBlocks: false);
        if (note == null || note.DeletedAt.HasValue) return;

        var vm = new NoteEditorViewModel(
            _repo, _media, _paths, noteId,
            status => SaveStatusText = status,
            (nid, title, icon, color) => UpdateTabHeader($"note:{nid}", title, icon, color),
            ShowNoteSettingsDialog,
            deletedNoteId =>
            {
                var tab = Tabs.FirstOrDefault(t => t.TabKey == $"note:{deletedNoteId}");
                if (tab != null) CloseTab(tab, recordHistory: false, saveBeforeClose: false);
            },
            voiceService: _voiceService);

        var newTab = new TabItemViewModel
        {
            TabKey = key,
            Kind = TabKind.Note,
            EntityId = noteId,
            Title = string.IsNullOrWhiteSpace(note.Title) ? "Başlıksız Not" : note.Title,
            IconKey = note.IconKey,
            ColorHex = note.ColorHex,
            Content = vm
        };
        Tabs.Add(newTab);
        SelectedTab = newTab;
    }

    public void OpenCategoryTab(string categoryId)
    {
        var key = $"category:{categoryId}";
        var existing = Tabs.FirstOrDefault(t => t.TabKey == key);
        if (existing != null)
        {
            SelectedTab = existing;
            return;
        }

        var cat = _repo.GetCategoryById(categoryId);
        if (cat == null || cat.DeletedAt.HasValue) return;

        var vm = new CategoryViewModel(
            _repo, categoryId,
            OpenItem,
            parentId => ShowCategoryDialog(parentId),
            CreateNewNote,
            ShowIconPickerDialog,
            ShowMaintenanceDialog,
            (cid, name, icon, color) => UpdateTabHeader($"category:{cid}", name, icon, color));

        var newTab = new TabItemViewModel
        {
            TabKey = key,
            Kind = TabKind.Category,
            EntityId = categoryId,
            Title = cat.Name,
            IconKey = cat.IconKey,
            ColorHex = cat.ColorHex,
            Content = vm
        };
        Tabs.Add(newTab);
        SelectedTab = newTab;
    }

    public void OpenPaymentsTab()
    {
        var existing = Tabs.FirstOrDefault(t => t.TabKey == "payments");
        if (existing != null) { SelectedTab = existing; return; }

        var vm = new PaymentsViewModel(_repo, () => ShowPaymentDialog(null), p => ShowPaymentDialog(p), _settingsStore, () => DashboardVm.Refresh());
        var tab = new TabItemViewModel
        {
            TabKey = "payments",
            Kind = TabKind.Payments,
            Title = "Ödemeler",
            IconKey = "credit-card",
            ColorHex = "#D97757",
            Content = vm
        };
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    public void OpenTrashTab()
    {
        var existing = Tabs.FirstOrDefault(t => t.TabKey == "trash");
        if (existing != null) { SelectedTab = existing; return; }

        var vm = new TrashViewModel(_repo);
        var tab = new TabItemViewModel
        {
            TabKey = "trash",
            Kind = TabKind.Trash,
            Title = "Çöp Kutusu",
            IconKey = "trash",
            ColorHex = "#E06C75",
            Content = vm
        };
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    public void OpenSettingsTab()
    {
        var existing = Tabs.FirstOrDefault(t => t.TabKey == "settings");
        if (existing != null) { SelectedTab = existing; return; }

        var vm = new SettingsViewModel(
            _paths, _settingsStore, _backupService, _syncService, _notifications,
            () =>
            {
                var refreshed = _settingsStore.Load();
                ThemeManager.ApplyTheme(refreshed.ThemeMode);
                SidebarPosition = refreshed.SidebarPosition;
                DashboardVm.ReloadLayoutFromSettings();
                _repo.RebuildSearchIndex();
                RebuildAllViews();
            },
            _updateService,
            info =>
            {
                AvailableUpdate = info;
                ShowUpdateDialog();
            },
            onSidebarPositionChanged: pos => SidebarPosition = pos,
            voiceService: _voiceService);

        var tab = new TabItemViewModel
        {
            TabKey = "settings",
            Kind = TabKind.Settings,
            Title = "Ayarlar",
            IconKey = "settings",
            ColorHex = "#95948E",
            Content = vm
        };
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    public void CloseTab(TabItemViewModel? tab) => CloseTab(tab, recordHistory: true, saveBeforeClose: true);

    private void CloseTab(TabItemViewModel? tab, bool recordHistory, bool saveBeforeClose = true)
    {
        if (tab == null || tab.IsPinnedTab) return;

        bool wasEmptyDraft = false;
        if (tab.Content is NoteEditorViewModel nvm)
        {
            if (nvm.IsEffectivelyEmptyDraft())
            {
                wasEmptyDraft = true;
                SaveStatusText = "Kaydedildi ✓";
            }
            else if (saveBeforeClose)
            {
                nvm.SaveImmediately();
            }
        }

        var idx = Tabs.IndexOf(tab);
        if (idx < 0) return;

        if (recordHistory && !wasEmptyDraft)
            _closedTabs.Push(new ClosedTabRecord(tab.Kind, tab.EntityId, tab.Title));

        Tabs.RemoveAt(idx);
        if (SelectedTab == tab)
        {
            SelectedTab = Tabs[Math.Max(0, idx - 1)];
        }
    }

    public void ReopenLastClosedTab()
    {
        while (_closedTabs.Count > 0)
        {
            var rec = _closedTabs.Pop();
            switch (rec.Kind)
            {
                case TabKind.Note when rec.EntityId != null:
                    if (_repo.GetNoteById(rec.EntityId, false) is { DeletedAt: null })
                    {
                        OpenNoteTab(rec.EntityId);
                        return;
                    }
                    break;
                case TabKind.Category when rec.EntityId != null:
                    if (_repo.GetCategoryById(rec.EntityId) is { DeletedAt: null })
                    {
                        OpenCategoryTab(rec.EntityId);
                        return;
                    }
                    break;
                case TabKind.Payments:
                    OpenPaymentsTab();
                    return;
                case TabKind.Trash:
                    OpenTrashTab();
                    return;
                case TabKind.Settings:
                    OpenSettingsTab();
                    return;
            }
        }
    }

    private void UpdateTabHeader(string tabKey, string title, string iconKey, string colorHex)
    {
        var tab = Tabs.FirstOrDefault(t => t.TabKey == tabKey);
        if (tab == null) return;
        tab.Title = title;
        tab.IconKey = iconKey;
        tab.ColorHex = colorHex;
    }

    #endregion

    #region CRUD & Dialog Helpers

    public void CreateNewNote(string? categoryId)
    {
        var draftNote = new NoteItem
        {
            CategoryId = categoryId,
            Title = "Yeni Not",
            IconKey = "file-text",
            ColorHex = "#95948E",
            Blocks = new()
            {
                new() { Type = BlockType.Text, Content = "", PosX = 24, PosY = 24, BlockWidth = 520, ZIndex = 1 }
            }
        };

        OpenDraftNoteTab(draftNote);
    }

    private void OpenDraftNoteTab(NoteItem draftNote)
    {
        var key = $"note:{draftNote.Id}";
        var vm = new NoteEditorViewModel(
            _repo, _media, _paths, draftNote.Id,
            status => SaveStatusText = status,
            (nid, title, icon, color) => UpdateTabHeader($"note:{nid}", title, icon, color),
            ShowNoteSettingsDialog,
            deletedNoteId =>
            {
                var tab = Tabs.FirstOrDefault(t => t.TabKey == $"note:{deletedNoteId}");
                if (tab != null) CloseTab(tab, recordHistory: false, saveBeforeClose: false);
            },
            unsavedDraftNote: draftNote,
            voiceService: _voiceService);

        var newTab = new TabItemViewModel
        {
            TabKey = key,
            Kind = TabKind.Note,
            EntityId = draftNote.Id,
            Title = draftNote.Title,
            IconKey = draftNote.IconKey,
            ColorHex = draftNote.ColorHex,
            Content = vm
        };
        Tabs.Add(newTab);
        SelectedTab = newTab;
    }

    public void ShowNoteSettingsDialog(NoteEditorViewModel editorVm)
    {
        editorVm.SaveImmediately();
        var dlg = new NoteSettingsDialog(editorVm.CurrentNoteSnapshot, _repo.GetAllCategories())
        {
            Owner = GetOwnerWindow?.Invoke()
        };

        if (dlg.ShowDialog() != true) return;

        switch (dlg.ResultAction)
        {
            case NoteSettingsDialogAction.Save:
                editorVm.ApplySettings(
                    dlg.NoteTitle,
                    dlg.SelectedCategoryId,
                    dlg.SelectedIconKey,
                    dlg.SelectedColorHex,
                    dlg.SelectedStatus,
                    dlg.IsTask,
                    dlg.IsTaskCompleted,
                    dlg.IsPinned,
                    dlg.SelectedDueDate,
                    dlg.MaintenanceIntervalDays,
                    dlg.MaintenanceNextCheckAt);

                if (dlg.SelectedCategoryId != null)
                    _expandedCategoryIds.Add(dlg.SelectedCategoryId);
                else
                    _expandedCategoryIds.Add(UncategorizedVirtualId);

                if (dlg.ConfigureMaintenanceAfterSave)
                    ShowMaintenanceDialog(editorVm.NoteId, false);
                break;

            case NoteSettingsDialogAction.ExportMarkdown:
                editorVm.ExportMarkdown();
                break;

            case NoteSettingsDialogAction.MoveToTrash:
                editorVm.MoveNoteToTrash();
                break;
        }
    }

    public void ShowCategoryDialog(string? parentCategoryId, CategoryItem? editExisting = null)
    {
        if (editExisting == null && parentCategoryId != null && _repo.GetCategoryDepth(parentCategoryId) >= AjandaRepository.MaxCategoryDepth)
        {
            System.Windows.MessageBox.Show(
                $"Kategori ağacı en fazla {AjandaRepository.MaxCategoryDepth} katman derinlikte olabilir.",
                "Katman Sınırı", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string? parentName = parentCategoryId != null ? _repo.GetCategoryById(parentCategoryId)?.Name : null;
        var dlg = new CategoryDialog(
            editExisting == null ? "Yeni Kategori" : "Kategoriyi Düzenle",
            parentName,
            editExisting)
        {
            Owner = GetOwnerWindow?.Invoke()
        };

        if (dlg.ShowDialog() == true)
        {
            var cat = editExisting ?? new CategoryItem { ParentId = parentCategoryId };
            cat.Name = dlg.CategoryName;
            cat.Status = ItemStatus.None;
            cat.IconKey = dlg.SelectedIconKey;
            cat.ColorHex = dlg.SelectedColorHex;
            _repo.SaveCategory(cat);
            if (parentCategoryId != null) _expandedCategoryIds.Add(parentCategoryId);
        }
    }

    public void ShowIconPickerDialog(string id, bool isCategory)
    {
        if (isCategory)
        {
            var cat = _repo.GetCategoryById(id);
            if (cat == null) return;
            var dlg = new IconPickerDialog(cat.IconKey, cat.ColorHex) { Owner = GetOwnerWindow?.Invoke() };
            if (dlg.ShowDialog() == true)
            {
                cat.IconKey = dlg.SelectedIconKey;
                cat.ColorHex = dlg.SelectedColorHex;
                _repo.SaveCategory(cat);
            }
        }
        else
        {
            var note = _repo.GetNoteById(id, false);
            if (note == null) return;
            var dlg = new IconPickerDialog(note.IconKey, note.ColorHex) { Owner = GetOwnerWindow?.Invoke() };
            if (dlg.ShowDialog() == true)
            {
                note.IconKey = dlg.SelectedIconKey;
                note.ColorHex = dlg.SelectedColorHex;
                _repo.SaveNote(note, saveBlocks: false);
            }
        }
    }

    public void ShowMaintenanceDialog(string id, bool isCategory)
    {
        string title;
        int? existingDays;
        DateTime? existingNext;

        if (isCategory)
        {
            var cat = _repo.GetCategoryById(id);
            if (cat == null) return;
            title = cat.Name;
            existingDays = cat.MaintenanceIntervalDays;
            existingNext = cat.NextCheckAt;
        }
        else
        {
            var note = _repo.GetNoteById(id, false);
            if (note == null) return;
            title = note.Title;
            existingDays = note.MaintenanceIntervalDays;
            existingNext = note.NextCheckAt;
        }

        var dlg = new MaintenanceDialog(title, existingDays, existingNext) { Owner = GetOwnerWindow?.Invoke() };
        if (dlg.ShowDialog() == true)
        {
            _repo.SetMaintenanceReminder(id, isCategory, dlg.IntervalDays, dlg.NextCheckDate);
            SaveStatusText = "Bakım hatırlatıcısı kuruldu ✓";
        }
    }

    public void ShowPaymentDialog(PaymentItem? existing)
    {
        var settings = _settingsStore.Load();
        var dlg = new PaymentDialog(existing, settings.CurrencySymbol) { Owner = GetOwnerWindow?.Invoke() };
        if (dlg.ShowDialog() == true)
        {
            _repo.SavePayment(dlg.ResultPayment);
            SaveStatusText = "Ödeme kaydedildi ✓";
        }
    }

    public async Task CheckForUpdatesSilentlyAsync()
    {
        try
        {
            var res = await _updateService.CheckForUpdatesAsync();
            if (res.Success && res.UpdateInfo is { IsUpdateAvailable: true } info)
            {
                AvailableUpdate = info;
                var key = $"upd:{info.LatestVersion.ToString(3)}";
                if (_settingsStore.Load().EnableNotifications && !_repo.HasNotificationBeenSentToday(key))
                {
                    _notifications.Send(
                        "Yeni Güncelleme Mevcut",
                        $"Kişisel Ajanda v{info.LatestVersion.ToString(3)} yayınlandı. Alt çubuktaki güncelleme butonuna tıklayarak kurabilirsin.");
                    _repo.MarkNotificationSentToday(key);
                }
            }
        }
        catch { }
    }

    public void ShowUpdateDialog()
    {
        if (AvailableUpdate == null || !AvailableUpdate.IsUpdateAvailable) return;
        var dlg = new UpdateDialog(_updateService, AvailableUpdate, () =>
        {
            foreach (var tab in Tabs)
            {
                if (tab.Content is NoteEditorViewModel nvm)
                    nvm.SaveImmediately();
            }
            _exitForUpdateCallback?.Invoke();
        })
        {
            Owner = GetOwnerWindow?.Invoke()
        };
        dlg.ShowDialog();
    }

    public void PinNode(TreeNodeViewModel node)
    {
        if (node.IsVirtualGroup) return;
        SetPinnedState(node.Id, node.IsCategory, isPinned: true);
    }

    public void UnpinItem(string id, bool isCategory)
    {
        SetPinnedState(id, isCategory, isPinned: false);
    }

    public void TogglePinNode(TreeNodeViewModel node)
    {
        if (node.IsVirtualGroup) return;
        SetPinnedState(node.Id, node.IsCategory, isPinned: !node.IsPinned);
    }

    private void SetPinnedState(string id, bool isCategory, bool isPinned)
    {
        if (isCategory)
        {
            var cat = _repo.GetCategoryById(id);
            if (cat == null || cat.IsPinned == isPinned) return;
            cat.IsPinned = isPinned;
            _repo.SaveCategory(cat);
        }
        else
        {
            var note = _repo.GetNoteById(id, false);
            if (note == null || note.IsPinned == isPinned) return;
            note.IsPinned = isPinned;
            _repo.SaveNote(note, saveBlocks: false);
        }
        SaveStatusText = isPinned ? "Sabitlendi ✓" : "Sabitlenenlerden kaldırıldı ✓";
    }

    public void DeleteTreeNode(TreeNodeViewModel node, bool requireConfirmation = true)
    {
        if (node.IsVirtualGroup) return;

        if (requireConfirmation)
        {
            var kindText = node.IsCategory ? "kategorisi (ve içindeki notlar)" : "notu";
            var confirm = System.Windows.MessageBox.Show(
                $"\"{node.Title}\" {kindText} çöp kutusuna taşınsın mı?\n(30 gün boyunca Çöp Kutusu'ndan geri yükleyebilirsin.)",
                "Çöp Kutusuna Taşı", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;
        }

        if (node.IsCategory)
        {
            _repo.SoftDeleteCategory(node.Id);
            var tab = Tabs.FirstOrDefault(t => t.TabKey == $"category:{node.Id}");
            if (tab != null) CloseTab(tab, recordHistory: false, saveBeforeClose: false);
        }
        else
        {
            _repo.SoftDeleteNote(node.Id);
            var tab = Tabs.FirstOrDefault(t => t.TabKey == $"note:{node.Id}");
            if (tab != null) CloseTab(tab, recordHistory: false, saveBeforeClose: false);
        }
        SaveStatusText = "Çöp kutusuna taşındı ✓";
    }

    #endregion
}
