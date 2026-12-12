using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using KisiselAjanda.Data;
using KisiselAjanda.Models;

namespace KisiselAjanda.ViewModels;

public class PaymentsViewModel : ObservableObject
{
    private static readonly CultureInfo TrCulture = new("tr-TR");
    private readonly AjandaRepository _repo;
    private readonly SettingsStore? _settingsStore;
    private readonly Action _addPaymentCallback;
    private readonly Action<PaymentItem> _editPaymentCallback;
    private readonly Action? _onCycleChanged;

    private string _monthTotalText = "0 TL";
    private string _monthRemainingText = "0 TL";
    private string _monthlyRecurringText = "0 TL";
    private string _yearlyRecurringText = "0 TL";
    private int _paymentCycleStartDay = 1;
    private string _currentCycleLabel = string.Empty;

    public string MonthTotalText { get => _monthTotalText; set => SetProperty(ref _monthTotalText, value); }
    public string MonthRemainingText { get => _monthRemainingText; set => SetProperty(ref _monthRemainingText, value); }
    public string MonthlyRecurringText { get => _monthlyRecurringText; set => SetProperty(ref _monthlyRecurringText, value); }
    public string YearlyRecurringText { get => _yearlyRecurringText; set => SetProperty(ref _yearlyRecurringText, value); }
    public string CurrentCycleLabel { get => _currentCycleLabel; set => SetProperty(ref _currentCycleLabel, value); }

    public IReadOnlyList<int> CycleDayOptions { get; } = Enumerable.Range(1, 28).ToList();

    public int PaymentCycleStartDay
    {
        get => _paymentCycleStartDay;
        set
        {
            var clamped = Math.Clamp(value, 1, 28);
            if (!SetProperty(ref _paymentCycleStartDay, clamped)) return;
            if (_settingsStore != null)
            {
                var s = _settingsStore.Load();
                s.PaymentCycleStartDay = clamped;
                _settingsStore.Save(s);
            }
            Refresh();
            _onCycleChanged?.Invoke();
        }
    }

    public ObservableCollection<PaymentItem> ActivePayments { get; } = new();
    public ObservableCollection<PaymentItem> CompletedOneTimePayments { get; } = new();
    public ObservableCollection<PaymentHistoryEntry> History { get; } = new();

    public ICommand AddPaymentCommand { get; }
    public ICommand EditPaymentCommand { get; }
    public ICommand MarkPaidCommand { get; }
    public ICommand DeletePaymentCommand { get; }

    public PaymentsViewModel(
        AjandaRepository repo,
        Action addPaymentCallback,
        Action<PaymentItem> editPaymentCallback,
        SettingsStore? settingsStore = null,
        Action? onCycleChanged = null)
    {
        _repo = repo;
        _settingsStore = settingsStore;
        _addPaymentCallback = addPaymentCallback;
        _editPaymentCallback = editPaymentCallback;
        _onCycleChanged = onCycleChanged;

        if (_settingsStore != null)
            _paymentCycleStartDay = Math.Clamp(_settingsStore.Load().PaymentCycleStartDay, 1, 28);

        AddPaymentCommand = new RelayCommand(() => _addPaymentCallback());
        EditPaymentCommand = new RelayCommand<PaymentItem>(p => { if (p != null) _editPaymentCallback(p); });
        MarkPaidCommand = new RelayCommand<PaymentItem>(p =>
        {
            if (p == null) return;
            _repo.MarkPaymentPaid(p.Id);
            Refresh();
        });
        DeletePaymentCommand = new RelayCommand<PaymentItem>(p =>
        {
            if (p == null) return;
            var confirm = System.Windows.MessageBox.Show(
                $"\"{p.Title}\" ödeme kaydı çöp kutusuna taşınsın mı?",
                "Ödemeyi Çöp Kutusuna Taşı", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (confirm != System.Windows.MessageBoxResult.Yes) return;
            _repo.SoftDeletePayment(p.Id);
            Refresh();
        });

        Refresh();
    }

    public void Refresh()
    {
        var all = _repo.GetAllPayments();
        ActivePayments.Clear();
        CompletedOneTimePayments.Clear();

        foreach (var p in all.Where(x => !x.IsPaid).OrderBy(x => x.DueDate))
            ActivePayments.Add(p);

        foreach (var p in all.Where(x => x.IsPaid).OrderByDescending(x => x.LastPaidAt))
            CompletedOneTimePayments.Add(p);

        History.Clear();
        foreach (var h in _repo.GetPaymentHistory(30))
            History.Add(h);

        if (_settingsStore != null)
        {
            var latestDay = Math.Clamp(_settingsStore.Load().PaymentCycleStartDay, 1, 28);
            if (_paymentCycleStartDay != latestDay)
            {
                _paymentCycleStartDay = latestDay;
                OnPropertyChanged(nameof(PaymentCycleStartDay));
            }
        }

        var (cycleStart, cycleEnd) = AjandaRepository.GetPaymentCycleRange(DateTime.Today, _paymentCycleStartDay);
        CurrentCycleLabel = _paymentCycleStartDay == 1
            ? cycleStart.ToString("MMMM yyyy", TrCulture)
            : $"{cycleStart.ToString("d MMMM", TrCulture)} – {cycleEnd.ToString("d MMMM", TrCulture)}";
        if (CurrentCycleLabel.Length > 0)
            CurrentCycleLabel = char.ToUpper(CurrentCycleLabel[0], TrCulture) + CurrentCycleLabel[1..];

        var (monthTotal, monthRemaining) = _repo.GetCurrentMonthPaymentTotals(_paymentCycleStartDay);
        var monthlyFixed = all.Where(x => !x.IsPaid && x.Recurrence == RecurrenceType.Monthly).Sum(x => x.Amount);
        var yearlyEstimate = monthlyFixed * 12 + all.Where(x => !x.IsPaid && x.Recurrence == RecurrenceType.Yearly).Sum(x => x.Amount);

        MonthTotalText = $"{monthTotal:N0} TL";
        MonthRemainingText = $"{monthRemaining:N0} TL";
        MonthlyRecurringText = $"{monthlyFixed:N0} TL / Ay";
        YearlyRecurringText = $"{yearlyEstimate:N0} TL / Yıl";
    }
}
