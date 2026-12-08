using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class TabItemViewModel : ObservableObject
{
    private string _title = string.Empty;
    private string _iconKey = "file-text";
    private string _colorHex = "#94A3B8";
    private bool _isActive;

    public string TabKey { get; init; } = string.Empty;
    public TabKind Kind { get; init; }
    public string? EntityId { get; init; }
    public bool IsPinnedTab { get; init; }
    public bool IsClosable => !IsPinnedTab;
    public object Content { get; init; } = null!;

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

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}

public record ClosedTabRecord(TabKind Kind, string? EntityId, string Title);
