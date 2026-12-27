using System.Windows;
using System.Windows.Controls;
using KisiselAjanda.Services;

namespace KisiselAjanda.Controls;

public partial class MaintenanceDialog : Window
{
    public int IntervalDays { get; private set; } = 30;
    public DateTime NextCheckDate { get; private set; } = DateTime.Today.AddDays(30);

    public MaintenanceDialog(string itemTitle, int? existingDays = null, DateTime? existingNext = null)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowMaximizeHelper.ApplyDwmTheme(this, ThemeManager.IsDark);
        HeaderText.Text = $"\"{itemTitle}\" için bakım hatırlatıcısı";
        IntervalDays = existingDays is > 0 ? existingDays.Value : 30;
        DaysBox.Text = IntervalDays.ToString();
        NextDatePicker.SelectedDate = existingNext ?? DateTime.Today.AddDays(IntervalDays);
    }

    private void IntervalCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DaysBox == null || NextDatePicker == null) return;
        if (IntervalCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var days) && days > 0)
        {
            DaysBox.Text = days.ToString();
            NextDatePicker.SelectedDate = DateTime.Today.AddDays(days);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(DaysBox.Text.Trim(), out var days) || days < 1)
            days = 30;

        IntervalDays = days;
        NextCheckDate = NextDatePicker.SelectedDate?.Date ?? DateTime.Today.AddDays(days);
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
