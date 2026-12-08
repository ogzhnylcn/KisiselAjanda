namespace KisiselAjanda.Models;

public class ChecklistEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = string.Empty;
    public bool IsChecked { get; set; }
}

public class NoteBlock
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string NoteId { get; set; } = string.Empty;
    public BlockType Type { get; set; } = BlockType.Text;
    public int SortOrder { get; set; }
    public string Content { get; set; } = string.Empty;
    public string Language { get; set; } = "csharp";
    public string ImageRelativePath { get; set; } = string.Empty;
    public string ImageCaption { get; set; } = string.Empty;
    public List<ChecklistEntry> ChecklistItems { get; set; } = new();

    // Freeform 2D Canvas layout properties
    public double PosX { get; set; } = 24;
    public double PosY { get; set; } = 24;
    public double BlockWidth { get; set; } = 520;
    public double BlockHeight { get; set; } = 0; // 0 = Auto height
    public int ZIndex { get; set; }
}

public class NoteItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? CategoryId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string IconKey { get; set; } = "file-text";
    public string ColorHex { get; set; } = "#94A3B8";
    public ItemStatus Status { get; set; } = ItemStatus.None;
    public bool IsTask { get; set; }
    public bool IsTaskCompleted { get; set; }
    public bool IsPinned { get; set; }
    public int SortOrder { get; set; }
    public DateTime? DueDate { get; set; }
    public int? MaintenanceIntervalDays { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public DateTime? NextCheckAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public DateTime? DeletedAt { get; set; }
    public List<NoteBlock> Blocks { get; set; } = new();

    public bool IsMaintenanceDue =>
        Status == ItemStatus.Completed &&
        NextCheckAt.HasValue &&
        NextCheckAt.Value.Date <= DateTime.Today;
}
