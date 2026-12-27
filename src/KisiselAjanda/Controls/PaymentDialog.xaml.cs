using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using KisiselAjanda.Models;
using KisiselAjanda.Services;

namespace KisiselAjanda.Controls;

public partial class PaymentDialog : Window
{
    public PaymentItem ResultPayment { get; private set; }

    public PaymentDialog(PaymentItem? existing = null, string defaultCurrency = "TL")
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowMaximizeHelper.ApplyDwmTheme(this, ThemeManager.IsDark);
        ResultPayment = existing != null
            ? new PaymentItem
            {
                Id = existing.Id,
                Title = existing.Title,
                Amount = existing.Amount,
                Currency = existing.Currency,
                DueDate = existing.DueDate,
                Recurrence = existing.Recurrence,
                CategoryTag = existing.CategoryTag,
                Notes = existing.Notes,
                IsPaid = existing.IsPaid,
                LastPaidAt = existing.LastPaidAt,
                NotifyDaysBefore = existing.NotifyDaysBefore,
                CreatedAt = existing.CreatedAt
            }
            : new PaymentItem { Currency = defaultCurrency, DueDate = DateTime.Today.AddDays(7) };

        Title = existing == null ? "Yeni Ödeme / Abonelik" : "Ödemeyi Düzenle";
        TitleBox.Text = ResultPayment.Title;
        AmountBox.Text = ResultPayment.Amount > 0 ? ResultPayment.Amount.ToString("0.##", CultureInfo.CurrentCulture) : "";
        DueDatePicker.SelectedDate = ResultPayment.DueDate;
        TagBox.Text = string.IsNullOrWhiteSpace(ResultPayment.CategoryTag) ? "Abonelik" : ResultPayment.CategoryTag;
        NotifyDaysBox.Text = ResultPayment.NotifyDaysBefore.ToString();
        NotesBox.Text = ResultPayment.Notes;

        foreach (ComboBoxItem item in CurrencyCombo.Items)
            if (string.Equals(item.Content?.ToString(), ResultPayment.Currency, StringComparison.OrdinalIgnoreCase))
                item.IsSelected = true;

        foreach (ComboBoxItem item in RecurrenceCombo.Items)
            if (string.Equals(item.Tag?.ToString(), ResultPayment.Recurrence.ToString(), StringComparison.OrdinalIgnoreCase))
                item.IsSelected = true;

        Loaded += (_, _) => TitleBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            System.Windows.MessageBox.Show("Lütfen ödeme adını girin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var amtText = AmountBox.Text.Trim().Replace(',', '.');
        if (!decimal.TryParse(amtText, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) || amount < 0)
        {
            System.Windows.MessageBox.Show("Geçerli bir tutar girin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultPayment.Title = TitleBox.Text.Trim();
        ResultPayment.Amount = amount;
        ResultPayment.Currency = (CurrencyCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "TL";
        ResultPayment.DueDate = DueDatePicker.SelectedDate?.Date ?? DateTime.Today;
        var recTag = (RecurrenceCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        ResultPayment.Recurrence = Enum.TryParse<RecurrenceType>(recTag, out var rec) ? rec : RecurrenceType.Monthly;
        ResultPayment.CategoryTag = TagBox.Text.Trim();
        ResultPayment.NotifyDaysBefore = int.TryParse(NotifyDaysBox.Text.Trim(), out var d) ? Math.Max(0, d) : 3;
        ResultPayment.Notes = NotesBox.Text.Trim();

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
