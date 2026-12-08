namespace KisiselAjanda.Models;

public class PaymentItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "TL";
    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(7);
    public RecurrenceType Recurrence { get; set; } = RecurrenceType.Monthly;
    public string CategoryTag { get; set; } = "Abonelik";
    public string Notes { get; set; } = string.Empty;
    public bool IsPaid { get; set; }
    public DateTime? LastPaidAt { get; set; }
    public int NotifyDaysBefore { get; set; } = 3;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public DateTime? DeletedAt { get; set; }

    public int DaysUntilDue => (DueDate.Date - DateTime.Today).Days;

    public string DaysRemainingText => DaysUntilDue switch
    {
        < 0 => $"{Math.Abs(DaysUntilDue)} gün gecikti",
        0 => "Bugün",
        1 => "Yarın",
        _ => $"{DaysUntilDue} gün kaldı"
    };

    public string FormattedAmount => $"{Amount:N0} {Currency} {Recurrence.ToShortSuffix()}".Trim();
}

public class PaymentHistoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string PaymentId { get; set; } = string.Empty;
    public string PaymentTitle { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "TL";
    public DateTime DueDateForPeriod { get; set; }
    public DateTime PaidAt { get; set; } = DateTime.Now;
}
