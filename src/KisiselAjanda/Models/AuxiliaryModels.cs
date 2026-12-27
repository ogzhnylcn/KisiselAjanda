namespace KisiselAjanda.Models;

public class NoteTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string IconKey { get; set; } = "sparkles";
    public string ColorHex { get; set; } = "#F59E0B";
    public ItemStatus DefaultStatus { get; set; } = ItemStatus.None;
    public bool DefaultIsTask { get; set; }
    public string BlocksJson { get; set; } = "[]";
    public bool IsBuiltIn { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class TrashEntry
{
    public string Id { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty; // "Category", "Note", "Payment"
    public string Title { get; set; } = string.Empty;
    public string IconKey { get; set; } = "file-text";
    public string ColorHex { get; set; } = "#94A3B8";
    public DateTime DeletedAt { get; set; }
    public int DaysRemaining => Math.Max(0, 30 - (DateTime.Today - DeletedAt.Date).Days);
    public string EntityTypeDisplay => EntityType switch
    {
        "Category" => "Kategori",
        "Note" => "Not",
        "Payment" => "Ödeme",
        _ => EntityType
    };
}

public class SearchResultItem
{
    public string Id { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty; // "Note", "Category", "Payment", "Command"
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Snippet { get; set; } = string.Empty;
    public string IconKey { get; set; } = "file-text";
    public string ColorHex { get; set; } = "#94A3B8";
    public ItemStatus Status { get; set; } = ItemStatus.None;
    public string? CommandKey { get; set; }
}

public class MaintenanceDueItem
{
    public string Id { get; set; } = string.Empty;
    public bool IsCategory { get; set; }
    public string Title { get; set; } = string.Empty;
    public string IconKey { get; set; } = "folder";
    public string ColorHex { get; set; } = "#34D399";
    public int IntervalDays { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public DateTime NextCheckAt { get; set; }

    public string SubtitleText
    {
        get
        {
            var intervalText = IntervalDays switch
            {
                30 => "1 ayda bir",
                90 => "3 ayda bir",
                180 => "6 ayda bir",
                365 => "1 yılda bir",
                _ => $"{IntervalDays} günde bir"
            };
            var last = LastCheckedAt.HasValue ? LastCheckedAt.Value.ToString("dd.MM.yyyy") : "İlk kontrol";
            return $"Son kontrol: {last} • Periyot: {intervalText}";
        }
    }
}

public class DashboardWidgetLayout
{
    public string WidgetId { get; set; } = string.Empty;
    public int Column { get; set; }
    public int ColumnSpan { get; set; } = 12;
    public double XRatio { get; set; } = -1;
    public double WidthRatio { get; set; } = -1;
    public double PosY { get; set; }
    public double Height { get; set; }
    public bool IsHidden { get; set; }
    public bool IsCollapsed { get; set; }
    public int ZIndex { get; set; } = 1;

    public DashboardWidgetLayout Clone() => new()
    {
        WidgetId = WidgetId,
        Column = Column,
        ColumnSpan = ColumnSpan,
        XRatio = XRatio,
        WidthRatio = WidthRatio,
        PosY = PosY,
        Height = Height,
        IsHidden = IsHidden,
        IsCollapsed = IsCollapsed,
        ZIndex = ZIndex
    };
}

public class AppSettings
{
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool StartMinimizedToTray { get; set; }
    public bool EnableNotifications { get; set; } = true;
    public int PaymentReminderDaysBefore { get; set; } = 3;
    public int PaymentCycleStartDay { get; set; } = 1;
    public bool AutoLocalBackupEnabled { get; set; } = true;
    public int LocalBackupRetentionDays { get; set; } = 7;
    public bool SidebarVisible { get; set; } = true;
    public double SidebarWidth { get; set; } = 265;
    public SidebarPosition SidebarPosition { get; set; } = SidebarPosition.Left;
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.Dark;
    public WhisperModelKind WhisperModel { get; set; } = WhisperModelKind.Base;
    public bool ShowDashboardStats { get; set; } = true;
    public List<DashboardWidgetLayout> DashboardLayout { get; set; } = new();
    public TreeSortMode TreeSortMode { get; set; } = TreeSortMode.NameAsc;
    public bool GoogleDriveEnabled { get; set; }
    public string GoogleClientId { get; set; } = string.Empty;
    public string GoogleClientSecret { get; set; } = string.Empty;
    public string GoogleAccountEmail { get; set; } = string.Empty;
    public DateTime? LastSyncAt { get; set; }
    public int AutoSyncIntervalMinutes { get; set; } = 5;
    public string CurrencySymbol { get; set; } = "TL";
    public bool HasSeededInitialData { get; set; }
}

public record IconDefinition(string Key, string Name, string Group, string PathData);
