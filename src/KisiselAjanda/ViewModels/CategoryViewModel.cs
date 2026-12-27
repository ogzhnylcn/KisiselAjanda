using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class CategoryChildRow : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public bool IsCategory { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string IconKey { get; init; } = "file-text";
    public string ColorHex { get; init; } = "#94A3B8";
    public ItemStatus Status { get; init; } = ItemStatus.None;
    public bool IsPinned { get; init; }
    public bool IsTask { get; init; }
    public bool IsTaskCompleted { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public class CategoryViewModel : ObservableObject
{
    private static readonly StringComparer TrComparer = StringComparer.Create(new CultureInfo("tr-TR"), ignoreCase: true);

    private readonly AjandaRepository _repo;
    private readonly Action<string, bool> _openItemCallback;
    private readonly Action<string?> _createSubCategoryCallback;
    private readonly Action<string?> _createNoteCallback;
    private readonly Action<string, bool> _pickIconCallback;
    private readonly Action<string, bool> _configureMaintenanceCallback;
    private readonly Action<string, string, string, string>? _tabHeaderUpdated;

    private CategoryItem _category = new();
    private string _breadcrumb = string.Empty;
    private CategoryViewMode _viewMode = CategoryViewMode.List;
    private TreeSortMode _sortMode = TreeSortMode.NameAsc;
    private bool _canAddSubCategory = true;

    public string CategoryId => _category.Id;

    public string Name
    {
        get => _category.Name;
        set
        {
            if (_category.Name == value) return;
            _category.Name = value;
            OnPropertyChanged();
            _repo.SaveCategory(_category);
            _tabHeaderUpdated?.Invoke(_category.Id, _category.Name, _category.IconKey, _category.ColorHex);
        }
    }

    public string IconKey => _category.IconKey;
    public string ColorHex => _category.ColorHex;
    public bool IsPinned => _category.IsPinned;
    public string Breadcrumb { get => _breadcrumb; set => SetProperty(ref _breadcrumb, value); }
    public bool CanAddSubCategory { get => _canAddSubCategory; set => SetProperty(ref _canAddSubCategory, value); }

    public ItemStatus Status
    {
        get => _category.Status;
        set
        {
            if (_category.Status == value) return;
            var wasCompleted = _category.Status == ItemStatus.Completed;
            _category.Status = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MaintenanceHint));
            OnPropertyChanged(nameof(ShowMaintenanceButton));
            _repo.SaveCategory(_category);

            if (!wasCompleted && value == ItemStatus.Completed && !_category.NextCheckAt.HasValue)
            {
                _configureMaintenanceCallback(_category.Id, true);
            }
        }
    }

    public bool ShowMaintenanceButton => _category.Status == ItemStatus.Completed;

    public string MaintenanceHint => _category.NextCheckAt.HasValue
        ? $"Sonraki bakım kontrolü: {_category.NextCheckAt.Value:dd.MM.yyyy}"
        : "Periyodik bakım hatırlatıcısı ekle";

    public CategoryViewMode ViewMode
    {
        get => _viewMode;
        set
        {
            if (SetProperty(ref _viewMode, value))
            {
                _category.ViewMode = value;
                _repo.SaveCategory(_category);
                OnPropertyChanged(nameof(IsListMode));
                OnPropertyChanged(nameof(IsCardMode));
            }
        }
    }

    public bool IsListMode => ViewMode == CategoryViewMode.List;
    public bool IsCardMode => ViewMode == CategoryViewMode.Card;

    public TreeSortMode SortMode
    {
        get => _sortMode;
        set
        {
            if (SetProperty(ref _sortMode, value))
                Refresh();
        }
    }

    public Array AllStatuses => Enum.GetValues(typeof(ItemStatus));
    public ObservableCollection<CategoryChildRow> Items { get; } = new();

    public ICommand OpenChildCommand { get; }
    public ICommand AddSubCategoryCommand { get; }
    public ICommand AddNoteCommand { get; }
    public ICommand SetListViewCommand { get; }
    public ICommand SetCardViewCommand { get; }
    public ICommand PickIconCommand { get; }
    public ICommand TogglePinCommand { get; }
    public ICommand ConfigureMaintenanceCommand { get; }
    public ICommand SortByStatusCommand { get; }
    public ICommand SortByNameCommand { get; }
    public ICommand SortByDateCommand { get; }

    public CategoryViewModel(
        AjandaRepository repo,
        string categoryId,
        Action<string, bool> openItemCallback,
        Action<string?> createSubCategoryCallback,
        Action<string?> createNoteCallback,
        Action<string, bool> pickIconCallback,
        Action<string, bool> configureMaintenanceCallback,
        Action<string, string, string, string>? tabHeaderUpdated = null)
    {
        _repo = repo;
        _openItemCallback = openItemCallback;
        _createSubCategoryCallback = createSubCategoryCallback;
        _createNoteCallback = createNoteCallback;
        _pickIconCallback = pickIconCallback;
        _configureMaintenanceCallback = configureMaintenanceCallback;
        _tabHeaderUpdated = tabHeaderUpdated;

        OpenChildCommand = new RelayCommand<CategoryChildRow>(row =>
        {
            if (row != null) _openItemCallback(row.Id, row.IsCategory);
        });
        AddSubCategoryCommand = new RelayCommand(() => _createSubCategoryCallback(_category.Id), () => CanAddSubCategory);
        AddNoteCommand = new RelayCommand(() => _createNoteCallback(_category.Id));
        SetListViewCommand = new RelayCommand(() => ViewMode = CategoryViewMode.List);
        SetCardViewCommand = new RelayCommand(() => ViewMode = CategoryViewMode.Card);
        PickIconCommand = new RelayCommand(() => _pickIconCallback(_category.Id, true));
        TogglePinCommand = new RelayCommand(() =>
        {
            _category.IsPinned = !_category.IsPinned;
            _repo.SaveCategory(_category);
            OnPropertyChanged(nameof(IsPinned));
        });
        ConfigureMaintenanceCommand = new RelayCommand(() => _configureMaintenanceCallback(_category.Id, true));
        SortByStatusCommand = new RelayCommand(() => SortMode = TreeSortMode.StatusPriority);
        SortByNameCommand = new RelayCommand(() => SortMode = TreeSortMode.NameAsc);
        SortByDateCommand = new RelayCommand(() => SortMode = TreeSortMode.UpdatedDesc);

        Load(categoryId);
    }

    public void Load(string categoryId)
    {
        var found = _repo.GetCategoryById(categoryId);
        if (found == null) return;
        _category = found;
        _viewMode = _category.ViewMode;
        Refresh();
    }

    public void Refresh()
    {
        var fresh = _repo.GetCategoryById(_category.Id);
        if (fresh == null) return;
        _category = fresh;

        var allCats = _repo.GetAllCategories();
        var catMap = allCats.ToDictionary(c => c.Id);
        Breadcrumb = AjandaRepository.BuildCategoryPath(_category.Id, catMap);
        CanAddSubCategory = _repo.GetCategoryDepth(_category.Id) < AjandaRepository.MaxCategoryDepth;

        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(IconKey));
        OnPropertyChanged(nameof(ColorHex));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(MaintenanceHint));
        OnPropertyChanged(nameof(ShowMaintenanceButton));
        OnPropertyChanged(nameof(IsListMode));
        OnPropertyChanged(nameof(IsCardMode));

        var rows = new List<CategoryChildRow>();

        foreach (var childCat in allCats.Where(c => c.ParentId == _category.Id))
        {
            var noteCount = _repo.GetAllNotes().Count(n => n.CategoryId == childCat.Id);
            var subCatCount = allCats.Count(c => c.ParentId == childCat.Id);
            rows.Add(new CategoryChildRow
            {
                Id = childCat.Id,
                IsCategory = true,
                Title = childCat.Name,
                Subtitle = $"Klasör • {subCatCount} alt kategori, {noteCount} not",
                IconKey = childCat.IconKey,
                ColorHex = childCat.ColorHex,
                Status = childCat.Status,
                IsPinned = childCat.IsPinned,
                UpdatedAt = childCat.UpdatedAt
            });
        }

        foreach (var note in _repo.GetAllNotes().Where(n => n.CategoryId == _category.Id))
        {
            rows.Add(new CategoryChildRow
            {
                Id = note.Id,
                IsCategory = false,
                Title = note.Title,
                Subtitle = $"Not • Güncelleme: {note.UpdatedAt:dd.MM.yyyy HH:mm}",
                IconKey = note.IconKey,
                ColorHex = note.ColorHex,
                Status = note.Status,
                IsPinned = note.IsPinned,
                IsTask = note.IsTask,
                IsTaskCompleted = note.IsTaskCompleted,
                UpdatedAt = note.UpdatedAt
            });
        }

        IEnumerable<CategoryChildRow> ordered = SortMode switch
        {
            TreeSortMode.StatusPriority => rows
                .OrderByDescending(r => r.IsCategory)
                .ThenBy(r => r.Status.GetSortPriority())
                .ThenBy(r => r.Title, TrComparer),
            TreeSortMode.UpdatedDesc => rows
                .OrderByDescending(r => r.IsCategory)
                .ThenByDescending(r => r.UpdatedAt)
                .ThenBy(r => r.Title, TrComparer),
            _ => rows
                .OrderByDescending(r => r.IsCategory)
                .ThenBy(r => r.Title, TrComparer)
        };

        Items.Clear();
        foreach (var r in ordered) Items.Add(r);
    }
}
