namespace KisiselAjanda.Models;

public class CategoryItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string IconKey { get; set; } = "folder";
    public string ColorHex { get; set; } = "#F59E0B";
    public ItemStatus Status { get; set; } = ItemStatus.None;
    public bool IsPinned { get; set; }
    public int SortOrder { get; set; }
    public CategoryViewMode ViewMode { get; set; } = CategoryViewMode.List;
    public DateTime? DueDate { get; set; }
    public int? MaintenanceIntervalDays { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public DateTime? NextCheckAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public DateTime? DeletedAt { get; set; }

    public bool IsMaintenanceDue =>
        Status == ItemStatus.Completed &&
        NextCheckAt.HasValue &&
        NextCheckAt.Value.Date <= DateTime.Today;
}
