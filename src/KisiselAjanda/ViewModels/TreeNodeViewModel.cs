using System.Collections.ObjectModel;
using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class TreeNodeViewModel : ObservableObject
{
    private string _title = string.Empty;
    private string _iconKey = "folder";
    private string _colorHex = "#F59E0B";
    private ItemStatus _status = ItemStatus.None;
    private bool _isPinned;
    private bool _isExpanded;
    private bool _isSelected;
    private bool _isTask;
    private bool _isTaskCompleted;
    private bool _hasMaintenanceDue;

    public string Id { get; init; } = string.Empty;
    public string? ParentId { get; set; }
    public bool IsCategory { get; init; }
    public bool IsVirtualGroup { get; init; }
    public int Depth { get; set; }

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public string IconKey
    {
        get => _iconKey;
        set => SetProperty(ref _iconKey, value);
    }

    public string ColorHex
    {
        get => _colorHex;
        set => SetProperty(ref _colorHex, value);
    }

    public ItemStatus Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsTask
    {
        get => _isTask;
        set => SetProperty(ref _isTask, value);
    }

    public bool IsTaskCompleted
    {
        get => _isTaskCompleted;
        set => SetProperty(ref _isTaskCompleted, value);
    }

    public bool HasMaintenanceDue
    {
        get => _hasMaintenanceDue;
        set => SetProperty(ref _hasMaintenanceDue, value);
    }

    public bool CanAddSubCategory => IsCategory && !IsVirtualGroup && Depth < 4;

    public int SubCategoryCount { get; set; }
    public int NoteCount { get; set; }
    public int ChildCount => Children.Count;

    public string ChildCountTooltip
    {
        get
        {
            if (IsVirtualGroup) return $"{NoteCount} kategorisiz not";
            if (SubCategoryCount > 0 && NoteCount > 0) return $"{SubCategoryCount} alt kategori, {NoteCount} not";
            if (SubCategoryCount > 0) return $"{SubCategoryCount} alt kategori";
            if (NoteCount > 0) return $"{NoteCount} not";
            return "Boş kategori";
        }
    }

    public ObservableCollection<TreeNodeViewModel> Children { get; } = new();
}

public class PinnedShortcutViewModel : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public bool IsCategory { get; init; }
    public string Title { get; init; } = string.Empty;
    public string IconKey { get; init; } = "file-text";
    public string ColorHex { get; init; } = "#F59E0B";
    public ItemStatus Status { get; init; } = ItemStatus.None;
}
