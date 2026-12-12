using System.Collections.ObjectModel;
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
    private readonly AppPaths _paths;
    private readonly SettingsStore _settingsStore;
    private readonly AjandaRepository _repo;
    private readonly MediaService _media;
    private readonly BackupService _backupService;
    private readonly GoogleDriveSyncService _syncService;
    private readonly NotificationService _notifications;
    private readonly UpdateService _updateService;
    private readonly Action? _exitForUpdateCallback;

    public const string UncategorizedVirtualId = "__uncategorized__";

    private readonly Stack<ClosedTabRecord> _closedTabs = new();
    private readonly HashSet<string> _expandedCategoryIds = new();
    private readonly DispatcherTimer _clockTimer;

    private TabItemViewModel? _selectedTab;
    private bool _isSidebarVisible = true;
    private TreeSortMode _treeSortMode = TreeSortMode.Manual;
    private int _trashCount;
    private string _saveStatusText = "Kaydedildi ✓";
    private string _syncStatusText = "Google Drive Bağlı Değil";
    private string _storageModeText = "SQLite Yerel Mod";
    private string _currentDateText = DateTime.Now.ToString("dd.MM.yyyy");
    private string _currentTimeText = DateTime.Now.ToString("HH:mm");
    private UpdateInfo? _availableUpdate;

    // Global Search / Command Palette
    private bool _isSearchOpen;
    private string _searchQuery = string.Empty;
    private SearchResultItem? _selectedSearchResult;

    public DashboardViewModel DashboardVm { get; }
    public ObservableCollection<TabItemViewModel> Tabs { get; } = new();
    public ObservableCollection<TreeNodeViewModel> CategoryTree { get; } = new();
    public ObservableCollection<PinnedShortcutViewModel> PinnedItems { get; } = new();
    public ObservableCollection<SearchResultItem> SearchResults { get; } = new();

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

    public TreeSortMode TreeSortMode
    {
        get => _treeSortMode;
        set
        {
            if (SetProperty(ref _treeSortMode, value))
            {
                var s = _settingsStore.Load();
                s.TreeSortMode = value;
                _settingsStore.Save(s);
                OnPropertyChanged(nameof(IsStatusSorted));
                RebuildTree();
            }
        }
    }

    public bool IsStatusSorted => TreeSortMode == TreeSortMode.StatusPriority;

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

    public bool IsSearchOpen
    {
        get => _isSearchOpen;
        set
        {
            if (SetProperty(ref _isSearchOpen, value))
            {
                if (value) RefreshSearchResults();
            }
        }
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
                RefreshSearchResults();
        }
    }

    public SearchResultItem? SelectedSearchResult
    {
        get => _selectedSearchResult;
        set => SetProperty(ref _selectedSearchResult, value);
    }

    // Commands
    public ICommand ToggleSidebarCommand { get; }
    public ICommand CloseTabCommand { get; }
    public ICommand CloseActiveTabCommand { get; }
    public ICommand ReopenClosedTabCommand { get; }
    public ICommand NewNoteCommand { get; }
    public ICommand NewCategoryCommand { get; }
    public ICommand ToggleTreeSortCommand { get; }
    public ICommand CollapseAllTreeCommand { get; }
    public ICommand OpenPaymentsTabCommand { get; }
    public ICommand OpenTrashTabCommand { get; }
    public ICommand OpenTemplatesTabCommand { get; }
    public ICommand OpenSettingsTabCommand { get; }
    public ICommand OpenSearchCommand { get; }
    public ICommand CloseSearchCommand { get; }
    public ICommand ExecuteSearchResultCommand { get; }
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
        Action? exitForUpdateCallback = null)
    {
        _paths = paths;
        _settingsStore = settingsStore;
        _repo = repo;
        _media = media;
        _backupService = backupService;
        _syncService = syncService;
        _notifications = notifications;
        _updateService = updateService ?? new UpdateService();
        _exitForUpdateCallback = exitForUpdateCallback;

        var settings = _settingsStore.Load();
        _isSidebarVisible = settings.SidebarVisible;
        _treeSortMode = settings.TreeSortMode;
        _syncStatusText = _syncService.StatusText;

        _syncService.SyncStatusChanged += msg =>
            System.Windows.Application.Current?.Dispatcher.Invoke(() => SyncStatusText = msg);

        DashboardVm = new DashboardViewModel(
            _repo,
            OpenItem,
            CreateNoteFromTemplate,
            OpenPaymentsTab,
            () => ShowPaymentDialog(null),
            ShowTemplateDialog,
            _settingsStore);

        var dashTab = new TabItemViewModel
        {
            TabKey = "dashboard",
            Kind = TabKind.Dashboard,
            Title = "Dashboard",
            IconKey = "home",
            ColorHex = "#F59E0B",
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
        ToggleTreeSortCommand = new RelayCommand(() =>
            TreeSortMode = TreeSortMode == TreeSortMode.StatusPriority ? TreeSortMode.Manual : TreeSortMode.StatusPriority);
        CollapseAllTreeCommand = new RelayCommand(() =>
        {
            _expandedCategoryIds.Clear();
            RebuildTree();
        });
        OpenPaymentsTabCommand = new RelayCommand(OpenPaymentsTab);
        OpenTrashTabCommand = new RelayCommand(OpenTrashTab);
        OpenTemplatesTabCommand = new RelayCommand(OpenTemplatesTab);
        OpenSettingsTabCommand = new RelayCommand(OpenSettingsTab);
        OpenSearchCommand = new RelayCommand(() =>
        {
            SearchQuery = string.Empty;
            IsSearchOpen = true;
        });
        CloseSearchCommand = new RelayCommand(() => IsSearchOpen = false);
        ExecuteSearchResultCommand = new RelayCommand<SearchResultItem>(ExecuteSearchResult);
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
                case TemplatesViewModel tplvm:
                    tplvm.Refresh();
                    break;
            }
        }
    }

    #region Tree Building & Actions

    public void RebuildTree()
    {
        // Capture current expansion state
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

        var categories = _repo.GetAllCategories();
        var notes = _repo.GetAllNotes();

        // Pinned sidebar list
        PinnedItems.Clear();
        foreach (var c in categories.Where(x => x.IsPinned))
        {
            PinnedItems.Add(new PinnedShortcutViewModel
            {
                Id = c.Id, IsCategory = true, Title = c.Name,
                IconKey = c.IconKey, ColorHex = c.ColorHex, Status = c.Status
            });
        }
        foreach (var n in notes.Where(x => x.IsPinned))
        {
            PinnedItems.Add(new PinnedShortcutViewModel
            {
                Id = n.Id, IsCategory = false, Title = n.Title,
                IconKey = n.IconKey, ColorHex = n.ColorHex, Status = n.Status
            });
        }

        var catsByParent = categories
            .GroupBy(c => c.ParentId ?? string.Empty)
            .ToDictionary(g => g.Key, g => g.ToList());
        var notesByCat = notes
            .GroupBy(n => n.CategoryId ?? string.Empty)
            .ToDictionary(g => g.Key, g => g.ToList());

        IEnumerable<CategoryItem> OrderCats(IEnumerable<CategoryItem> list) => TreeSortMode switch
        {
            TreeSortMode.StatusPriority => list.OrderBy(c => c.Status.GetSortPriority()).ThenBy(c => c.Name),
            TreeSortMode.NameAsc => list.OrderBy(c => c.Name),
            TreeSortMode.UpdatedDesc => list.OrderByDescending(c => c.UpdatedAt),
            _ => list.OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
        };

        IEnumerable<NoteItem> OrderNotes(IEnumerable<NoteItem> list) => TreeSortMode switch
        {
            TreeSortMode.StatusPriority => list.OrderBy(n => n.Status.GetSortPriority()).ThenBy(n => n.Title),
            TreeSortMode.NameAsc => list.OrderBy(n => n.Title),
            TreeSortMode.UpdatedDesc => list.OrderByDescending(n => n.UpdatedAt),
            _ => list.OrderBy(n => n.SortOrder).ThenByDescending(n => n.UpdatedAt)
        };

        TreeNodeViewModel BuildCatNode(CategoryItem c, int depth)
        {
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
                IsExpanded = _expandedCategoryIds.Contains(c.Id),
                HasMaintenanceDue = c.IsMaintenanceDue
            };

            if (catsByParent.TryGetValue(c.Id, out var subCats))
            {
                node.SubCategoryCount = subCats.Count;
                foreach (var sc in OrderCats(subCats))
                    node.Children.Add(BuildCatNode(sc, depth + 1));
            }

            if (notesByCat.TryGetValue(c.Id, out var catNotes))
            {
                node.NoteCount = catNotes.Count;
                foreach (var n in OrderNotes(catNotes))
                {
                    node.Children.Add(new TreeNodeViewModel
                    {
                        Id = n.Id,
                        ParentId = c.Id,
                        IsCategory = false,
                        Depth = depth + 1,
                        Title = string.IsNullOrWhiteSpace(n.Title) ? "Başlıksız Not" : n.Title,
                        IconKey = n.IconKey,
                        ColorHex = n.ColorHex,
                        Status = n.Status,
                        IsPinned = n.IsPinned,
                        IsTask = n.IsTask,
                        IsTaskCompleted = n.IsTaskCompleted,
                        HasMaintenanceDue = n.IsMaintenanceDue
                    });
                }
            }

            return node;
        }

        CategoryTree.Clear();
        if (catsByParent.TryGetValue(string.Empty, out var rootCats))
        {
            foreach (var rc in OrderCats(rootCats))
                CategoryTree.Add(BuildCatNode(rc, 1));
        }

        // Uncategorized notes (new notes or template notes without a category) grouped cleanly
        if (notesByCat.TryGetValue(string.Empty, out var rootNotes) && rootNotes.Count > 0)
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
                ColorHex = "#94A3B8",
                IsExpanded = _expandedCategoryIds.Contains(UncategorizedVirtualId),
                NoteCount = rootNotes.Count
            };

            foreach (var n in OrderNotes(rootNotes))
            {
                uncatGroup.Children.Add(new TreeNodeViewModel
                {
                    Id = n.Id,
                    ParentId = null,
                    IsCategory = false,
                    Depth = 2,
                    Title = string.IsNullOrWhiteSpace(n.Title) ? "Başlıksız Not" : n.Title,
                    IconKey = n.IconKey,
                    ColorHex = n.ColorHex,
                    Status = n.Status,
                    IsPinned = n.IsPinned,
                    IsTask = n.IsTask,
                    IsTaskCompleted = n.IsTaskCompleted,
                    HasMaintenanceDue = n.IsMaintenanceDue
                });
            }

            CategoryTree.Insert(0, uncatGroup);
        }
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
            });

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
            ColorHex = "#F59E0B",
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
            ColorHex = "#F87171",
            Content = vm
        };
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    public void OpenTemplatesTab()
    {
        var existing = Tabs.FirstOrDefault(t => t.TabKey == "templates");
        if (existing != null) { SelectedTab = existing; return; }

        var vm = new TemplatesViewModel(_repo, CreateNoteFromTemplate, ShowTemplateDialog);
        var tab = new TabItemViewModel
        {
            TabKey = "templates",
            Kind = TabKind.Templates,
            Title = "Şablonlar",
            IconKey = "sparkles",
            ColorHex = "#A78BFA",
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
                _repo.RebuildSearchIndex();
                RebuildAllViews();
            },
            _updateService,
            info =>
            {
                AvailableUpdate = info;
                ShowUpdateDialog();
            });
        var tab = new TabItemViewModel
        {
            TabKey = "settings",
            Kind = TabKind.Settings,
            Title = "Ayarlar",
            IconKey = "settings",
            ColorHex = "#94A3B8",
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
                case TabKind.Templates:
                    OpenTemplatesTab();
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
            ColorHex = "#94A3B8",
            Blocks = new()
            {
                new() { Type = BlockType.Text, Content = "", PosX = 24, PosY = 24, BlockWidth = 520, ZIndex = 1 }
            }
        };

        OpenDraftNoteTab(draftNote);
    }

    public void CreateNoteFromTemplate(NoteTemplate template)
    {
        var draftNote = _repo.BuildDraftNoteFromTemplate(template);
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
            unsavedDraftNote: draftNote);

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
            // Flush all open notes cleanly before installer updates files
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

    public void ShowTemplateDialog()
    {
        var dlg = new TemplateDialog { Owner = GetOwnerWindow?.Invoke() };
        if (dlg.ShowDialog() == true)
        {
            _repo.SaveTemplate(dlg.ResultTemplate);
            SaveStatusText = "Şablon oluşturuldu ✓";
        }
    }

    public void TogglePinNode(TreeNodeViewModel node)
    {
        if (node.IsVirtualGroup) return;
        if (node.IsCategory)
        {
            var cat = _repo.GetCategoryById(node.Id);
            if (cat == null) return;
            cat.IsPinned = !cat.IsPinned;
            _repo.SaveCategory(cat);
        }
        else
        {
            var note = _repo.GetNoteById(node.Id, false);
            if (note == null) return;
            note.IsPinned = !note.IsPinned;
            _repo.SaveNote(note, saveBlocks: false);
        }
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

    #region Global Search & Command Palette (Ctrl+F / Ctrl+K)

    private void RefreshSearchResults()
    {
        SearchResults.Clear();
        var q = SearchQuery.Trim();

        var commands = new List<SearchResultItem>
        {
            new() { EntityType = "Command", CommandKey = "new-note", Title = "Yeni Not Oluştur", Subtitle = "Hızlı Komut • Ctrl + N", IconKey = "file-text", ColorHex = "#F59E0B" },
            new() { EntityType = "Command", CommandKey = "new-cat", Title = "Yeni Kategori Oluştur", Subtitle = "Hızlı Komut", IconKey = "folder", ColorHex = "#F59E0B" },
            new() { EntityType = "Command", CommandKey = "new-pay", Title = "Yeni Ödeme / Abonelik Ekle", Subtitle = "Hızlı Komut", IconKey = "credit-card", ColorHex = "#34D399" },
            new() { EntityType = "Command", CommandKey = "open-pay", Title = "Ödemeler & Abonelikler Sekmesini Aç", Subtitle = "Navigasyon", IconKey = "wallet", ColorHex = "#60A5FA" },
            new() { EntityType = "Command", CommandKey = "open-tpl", Title = "Hazır Şablonları Aç", Subtitle = "Navigasyon", IconKey = "sparkles", ColorHex = "#A78BFA" },
            new() { EntityType = "Command", CommandKey = "open-trash", Title = "Çöp Kutusunu Aç", Subtitle = "Navigasyon", IconKey = "trash", ColorHex = "#F87171" },
            new() { EntityType = "Command", CommandKey = "open-settings", Title = "Ayarları Aç", Subtitle = "Navigasyon", IconKey = "settings", ColorHex = "#94A3B8" }
        };

        if (string.IsNullOrEmpty(q))
        {
            foreach (var c in commands) SearchResults.Add(c);
            foreach (var n in _repo.GetAllNotes().OrderByDescending(x => x.UpdatedAt).Take(6))
            {
                SearchResults.Add(new SearchResultItem
                {
                    Id = n.Id, EntityType = "Note", Title = n.Title,
                    Subtitle = $"Son güncellenen • {n.UpdatedAt:dd.MM.yyyy HH:mm}",
                    IconKey = n.IconKey, ColorHex = n.ColorHex, Status = n.Status
                });
            }
        }
        else
        {
            foreach (var item in _repo.SearchAll(q, 25))
                SearchResults.Add(item);

            foreach (var c in commands.Where(x => x.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
                SearchResults.Add(c);
        }

        SelectedSearchResult = SearchResults.FirstOrDefault();
    }

    public void ExecuteSearchResult(SearchResultItem? item)
    {
        item ??= SelectedSearchResult;
        if (item == null) return;
        IsSearchOpen = false;

        switch (item.EntityType)
        {
            case "Note":
                OpenNoteTab(item.Id);
                break;
            case "Category":
                OpenCategoryTab(item.Id);
                break;
            case "Payment":
                OpenPaymentsTab();
                break;
            case "Command":
                switch (item.CommandKey)
                {
                    case "new-note": CreateNewNote(null); break;
                    case "new-cat": ShowCategoryDialog(null); break;
                    case "new-pay": ShowPaymentDialog(null); break;
                    case "open-pay": OpenPaymentsTab(); break;
                    case "open-tpl": OpenTemplatesTab(); break;
                    case "open-trash": OpenTrashTab(); break;
                    case "open-settings": OpenSettingsTab(); break;
                }
                break;
        }
    }

    #endregion
}
