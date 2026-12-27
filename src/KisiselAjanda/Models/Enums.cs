namespace KisiselAjanda.Models;

public enum ItemStatus
{
    None = 0,
    InProgress = 1,
    Maintenance = 2,
    Idea = 3,
    Deferred = 4,
    Completed = 5,
    Cancelled = 6
}

public enum BlockType
{
    Text = 0,
    Checklist = 1,
    Code = 2,
    Image = 3,
    Pdf = 4
}

public enum RecurrenceType
{
    OneTime = 0,
    Monthly = 1,
    Yearly = 2
}

public enum CategoryViewMode
{
    List = 0,
    Card = 1
}

public enum TabKind
{
    Dashboard = 0,
    Note = 1,
    Category = 2,
    Payments = 3,
    Trash = 4,
    Templates = 5,
    Settings = 6
}

public enum TreeSortMode
{
    Manual = 0,
    StatusPriority = 1,
    NameAsc = 2,
    UpdatedDesc = 3
}

public enum AppThemeMode
{
    Dark = 0,
    Light = 1
}

public enum SidebarPosition
{
    Left = 0,
    Right = 1
}

public enum WhisperModelKind
{
    Base = 0,
    Small = 1
}

public static class EnumExtensions
{
    public static string ToDisplayName(this ItemStatus status) => status switch
    {
        ItemStatus.None => "Yok (Standart)",
        ItemStatus.InProgress => "Devam Ediyor",
        ItemStatus.Maintenance => "Bakımda / Güncelleniyor",
        ItemStatus.Idea => "Fikir Aşamasında",
        ItemStatus.Deferred => "İleri Tarihe Taşındı",
        ItemStatus.Completed => "Tamamlandı",
        ItemStatus.Cancelled => "İptal",
        _ => "Yok"
    };

    public static int GetSortPriority(this ItemStatus status) => status switch
    {
        ItemStatus.InProgress => 1,
        ItemStatus.Maintenance => 2,
        ItemStatus.Idea => 3,
        ItemStatus.Deferred => 4,
        ItemStatus.Completed => 5,
        ItemStatus.Cancelled => 6,
        ItemStatus.None => 7,
        _ => 99
    };

    public static string GetBadgeForeground(this ItemStatus status) => status switch
    {
        ItemStatus.InProgress => "#F59E0B",
        ItemStatus.Maintenance => "#60A5FA",
        ItemStatus.Idea => "#A78BFA",
        ItemStatus.Deferred => "#F472B6",
        ItemStatus.Completed => "#34D399",
        ItemStatus.Cancelled => "#94A3B8",
        _ => "#64748B"
    };

    public static string GetBadgeBackground(this ItemStatus status) => status switch
    {
        ItemStatus.InProgress => "#2B2212",
        ItemStatus.Maintenance => "#17253D",
        ItemStatus.Idea => "#241B3A",
        ItemStatus.Deferred => "#33192B",
        ItemStatus.Completed => "#122B24",
        ItemStatus.Cancelled => "#1E2430",
        _ => "#1E2430"
    };

    public static string ToDisplayName(this RecurrenceType recurrence) => recurrence switch
    {
        RecurrenceType.Monthly => "Aylık",
        RecurrenceType.Yearly => "Yıllık",
        RecurrenceType.OneTime => "Tek Seferlik",
        _ => "Tek Seferlik"
    };

    public static string ToShortSuffix(this RecurrenceType recurrence) => recurrence switch
    {
        RecurrenceType.Monthly => "/ Ay",
        RecurrenceType.Yearly => "/ Yıl",
        RecurrenceType.OneTime => "(Tek)",
        _ => ""
    };
}
