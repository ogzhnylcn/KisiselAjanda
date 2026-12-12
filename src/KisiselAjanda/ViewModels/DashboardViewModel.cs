using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class DashboardProjectRow : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public bool IsCategory { get; init; }
    public string Title { get; init; } = string.Empty;
    public string CategoryTag { get; init; } = string.Empty;
    public string IconKey { get; init; } = "file-text";
    public string ColorHex { get; init; } = "#F59E0B";
    public ItemStatus Status { get; init; } = ItemStatus.InProgress;
    public DateTime? DueDate { get; init; }
}

public class DashboardViewModel : ObservableObject
{
    private static readonly CultureInfo TrCulture = new("tr-TR");
    private readonly AjandaRepository _repo;
    private readonly SettingsStore? _settingsStore;
    private readonly Action<string, bool> _openItemCallback;
    private readonly Action<NoteTemplate> _useTemplateCallback;
    private readonly Action _openPaymentsCallback;
    private readonly Action _addPaymentCallback;
    private readonly Action _addTemplateCallback;

    private string _todayHeaderText = string.Empty;
    private int _activeProjectCount;
    private int _maintenanceDueCount;
    private int _upcomingPaymentCount;
    private int _completedCount;
    private string _monthlyTotalText = string.Empty;
    private string _monthlyRemainingHint = string.Empty;

    public string TodayHeaderText { get => _todayHeaderText; set => SetProperty(ref _todayHeaderText, value); }
    public int ActiveProjectCount { get => _activeProjectCount; set => SetProperty(ref _activeProjectCount, value); }
    public int MaintenanceDueCount { get => _maintenanceDueCount; set => SetProperty(ref _maintenanceDueCount, value); }
    public int UpcomingPaymentCount { get => _upcomingPaymentCount; set => SetProperty(ref _upcomingPaymentCount, value); }
    public int CompletedCount { get => _completedCount; set => SetProperty(ref _completedCount, value); }
    public string MonthlyTotalText { get => _monthlyTotalText; set => SetProperty(ref _monthlyTotalText, value); }
    public string MonthlyRemainingHint { get => _monthlyRemainingHint; set => SetProperty(ref _monthlyRemainingHint, value); }

    public ObservableCollection<DashboardProjectRow> ActiveItems { get; } = new();
    public ObservableCollection<MaintenanceDueItem> MaintenanceDueItems { get; } = new();
    public ObservableCollection<PaymentItem> UpcomingPayments { get; } = new();
    public ObservableCollection<NoteTemplate> QuickTemplates { get; } = new();
    public ObservableCollection<PinnedShortcutViewModel> PinnedShortcuts { get; } = new();

    public ICommand OpenProjectRowCommand { get; }
    public ICommand MarkMaintenanceUpToDateCommand { get; }
    public ICommand MarkMaintenanceNeedsUpdateCommand { get; }
    public ICommand OpenMaintenanceItemCommand { get; }
    public ICommand MarkPaymentPaidCommand { get; }
    public ICommand OpenPaymentsTabCommand { get; }
    public ICommand AddPaymentCommand { get; }
    public ICommand UseTemplateCommand { get; }
    public ICommand AddTemplateCommand { get; }
    public ICommand OpenPinnedCommand { get; }

    public DashboardViewModel(
        AjandaRepository repo,
        Action<string, bool> openItemCallback,
        Action<NoteTemplate> useTemplateCallback,
        Action openPaymentsCallback,
        Action addPaymentCallback,
        Action addTemplateCallback,
        SettingsStore? settingsStore = null)
    {
        _repo = repo;
        _settingsStore = settingsStore;
        _openItemCallback = openItemCallback;
        _useTemplateCallback = useTemplateCallback;
        _openPaymentsCallback = openPaymentsCallback;
        _addPaymentCallback = addPaymentCallback;
        _addTemplateCallback = addTemplateCallback;

        OpenProjectRowCommand = new RelayCommand<DashboardProjectRow>(row =>
        {
            if (row != null) _openItemCallback(row.Id, row.IsCategory);
        });

        MarkMaintenanceUpToDateCommand = new RelayCommand<MaintenanceDueItem>(item =>
        {
            if (item == null) return;
            _repo.MarkMaintenanceUpToDate(item.Id, item.IsCategory);
        });

        MarkMaintenanceNeedsUpdateCommand = new RelayCommand<MaintenanceDueItem>(item =>
        {
            if (item == null) return;
            _repo.MarkMaintenanceNeedsUpdate(item.Id, item.IsCategory);
        });

        OpenMaintenanceItemCommand = new RelayCommand<MaintenanceDueItem>(item =>
        {
            if (item != null) _openItemCallback(item.Id, item.IsCategory);
        });

        MarkPaymentPaidCommand = new RelayCommand<PaymentItem>(pay =>
        {
            if (pay == null) return;
            _repo.MarkPaymentPaid(pay.Id);
        });

        OpenPaymentsTabCommand = new RelayCommand(() => _openPaymentsCallback());
        AddPaymentCommand = new RelayCommand(() => _addPaymentCallback());
        UseTemplateCommand = new RelayCommand<NoteTemplate>(tpl =>
        {
            if (tpl != null) _useTemplateCallback(tpl);
        });
        AddTemplateCommand = new RelayCommand(() => _addTemplateCallback());
        OpenPinnedCommand = new RelayCommand<PinnedShortcutViewModel>(pin =>
        {
            if (pin != null) _openItemCallback(pin.Id, pin.IsCategory);
        });

        Refresh();
    }

    public void Refresh()
    {
        var today = DateTime.Today;
        var dateLabel = today.ToString("d MMMM yyyy, dddd", TrCulture);
        TodayHeaderText = $"{dateLabel} • Genel Bakış";

        var categories = _repo.GetAllCategories();
        var catMap = categories.ToDictionary(c => c.Id);
        var notes = _repo.GetAllNotes();
        var payments = _repo.GetAllPayments();

        // Active projects & tasks list (no completed items, no quick-complete checkbox)
        var activeRows = new List<DashboardProjectRow>();

        foreach (var cat in categories)
        {
            bool include = cat.Status is ItemStatus.InProgress or ItemStatus.Maintenance or ItemStatus.Idea
                || (cat.Status == ItemStatus.Deferred && (!cat.DueDate.HasValue || cat.DueDate.Value.Date <= today.AddDays(14)));
            if (!include) continue;

            var tag = "Kategori";
            if (cat.ParentId != null && catMap.TryGetValue(cat.ParentId, out var parent))
                tag = parent.Name.Split(' ')[0];

            activeRows.Add(new DashboardProjectRow
            {
                Id = cat.Id,
                IsCategory = true,
                Title = cat.Name,
                CategoryTag = tag,
                IconKey = cat.IconKey,
                ColorHex = cat.ColorHex,
                Status = cat.Status,
                DueDate = cat.DueDate
            });
        }

        foreach (var note in notes)
        {
            if (note.Status is ItemStatus.Completed or ItemStatus.Cancelled) continue;
            if (note.IsTask && note.IsTaskCompleted) continue;

            bool include = note.Status is ItemStatus.InProgress or ItemStatus.Maintenance or ItemStatus.Idea
                || (note.Status == ItemStatus.Deferred && (!note.DueDate.HasValue || note.DueDate.Value.Date <= today.AddDays(14)))
                || (note.IsTask && !note.IsTaskCompleted);

            if (!include) continue;

            var tag = "Kategorisiz";
            if (note.CategoryId != null && catMap.TryGetValue(note.CategoryId, out var c))
            {
                var top = c;
                while (top.ParentId != null && catMap.TryGetValue(top.ParentId, out var p))
                    top = p;
                tag = top.Name.Split(' ')[0];
            }

            activeRows.Add(new DashboardProjectRow
            {
                Id = note.Id,
                IsCategory = false,
                Title = string.IsNullOrWhiteSpace(note.Title) ? "Başlıksız Not" : note.Title,
                CategoryTag = tag,
                IconKey = note.IconKey,
                ColorHex = note.ColorHex,
                Status = note.Status == ItemStatus.None ? ItemStatus.InProgress : note.Status,
                DueDate = note.DueDate
            });
        }

        ActiveItems.Clear();
        foreach (var r in activeRows
            .OrderBy(x => x.Status.GetSortPriority())
            .ThenBy(x => x.DueDate ?? DateTime.MaxValue)
            .Take(10))
        {
            ActiveItems.Add(r);
        }

        // Maintenance Due
        var dueList = _repo.GetMaintenanceDueItems();
        MaintenanceDueItems.Clear();
        foreach (var m in dueList) MaintenanceDueItems.Add(m);

        // Upcoming Payments (unpaid, ordered by soonest)
        var unpaidPayments = payments.Where(p => !p.IsPaid).OrderBy(p => p.DueDate).ToList();
        UpcomingPayments.Clear();
        foreach (var p in unpaidPayments.Take(5)) UpcomingPayments.Add(p);

        var cycleDay = _settingsStore != null ? Math.Clamp(_settingsStore.Load().PaymentCycleStartDay, 1, 28) : 1;
        var (cycleStart, cycleEnd) = AjandaRepository.GetPaymentCycleRange(today, cycleDay);
        var (monthTotal, monthRemaining) = _repo.GetCurrentMonthPaymentTotals(cycleDay, today);
        string periodPrefix;
        if (cycleDay == 1)
        {
            var monthName = TrCulture.DateTimeFormat.GetMonthName(today.Month);
            periodPrefix = char.ToUpper(monthName[0], TrCulture) + monthName[1..];
        }
        else
        {
            periodPrefix = $"{cycleStart.ToString("d MMM", TrCulture)} – {cycleEnd.ToString("d MMM", TrCulture)}";
        }
        MonthlyTotalText = $"{periodPrefix} Toplam Ödeme: {monthTotal:N0} TL";
        MonthlyRemainingHint = monthRemaining != monthTotal
            ? $"Kalan: {monthRemaining:N0} TL"
            : string.Empty;

        // Show ALL templates so user-created templates appear right away
        QuickTemplates.Clear();
        foreach (var t in _repo.GetAllTemplates())
            QuickTemplates.Add(t);

        // Pinned shortcuts
        PinnedShortcuts.Clear();
        foreach (var c in categories.Where(x => x.IsPinned))
        {
            PinnedShortcuts.Add(new PinnedShortcutViewModel
            {
                Id = c.Id,
                IsCategory = true,
                Title = c.Name,
                IconKey = c.IconKey,
                ColorHex = c.ColorHex,
                Status = c.Status
            });
        }
        foreach (var n in notes.Where(x => x.IsPinned))
        {
            PinnedShortcuts.Add(new PinnedShortcutViewModel
            {
                Id = n.Id,
                IsCategory = false,
                Title = n.Title,
                IconKey = n.IconKey,
                ColorHex = n.ColorHex,
                Status = n.Status
            });
        }

        // Top 4 counters
        ActiveProjectCount = notes.Count(n => n.Status is ItemStatus.InProgress or ItemStatus.Maintenance)
            + categories.Count(c => c.Status is ItemStatus.InProgress or ItemStatus.Maintenance);
        MaintenanceDueCount = dueList.Count;
        UpcomingPaymentCount = unpaidPayments.Count(p => p.DaysUntilDue <= 30);
        CompletedCount = notes.Count(n => n.Status == ItemStatus.Completed || (n.IsTask && n.IsTaskCompleted))
            + categories.Count(c => c.Status == ItemStatus.Completed);
    }
}
