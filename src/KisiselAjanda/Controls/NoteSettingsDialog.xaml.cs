using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KisiselAjanda.Data;
using KisiselAjanda.Models;
using KisiselAjanda.Services;

namespace KisiselAjanda.Controls;

public enum NoteSettingsDialogAction
{
    Cancel,
    Save,
    MoveToTrash,
    ExportMarkdown
}

public class CategoryOption
{
    public string? CategoryId { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public override string ToString() => DisplayName;
}

public partial class NoteSettingsDialog : Window
{
    public NoteSettingsDialogAction ResultAction { get; private set; } = NoteSettingsDialogAction.Cancel;

    public string NoteTitle => TitleBox.Text.Trim();
    public string? SelectedCategoryId => (CategoryCombo.SelectedItem as CategoryOption)?.CategoryId;
    public string SelectedIconKey { get; private set; }
    public string SelectedColorHex { get; private set; }
    public ItemStatus SelectedStatus => StatusCombo.SelectedItem is ItemStatus st ? st : ItemStatus.None;
    public DateTime? SelectedDueDate => DueDatePicker.SelectedDate?.Date;
    public bool IsTask => IsTaskCheck.IsChecked == true;
    public bool IsTaskCompleted => IsTask && IsTaskCompletedCheck.IsChecked == true;
    public bool IsPinned => IsPinnedCheck.IsChecked == true;
    public bool ConfigureMaintenanceAfterSave { get; private set; }

    public int? MaintenanceIntervalDays { get; private set; }
    public DateTime? MaintenanceNextCheckAt { get; private set; }

    private readonly ItemStatus _initialStatus;

    public NoteSettingsDialog(NoteItem note, List<CategoryItem> allCategories)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowMaximizeHelper.ApplyDwmTheme(this, ThemeManager.IsDark);

        _initialStatus = note.Status;
        SelectedIconKey = string.IsNullOrWhiteSpace(note.IconKey) ? "file-text" : note.IconKey;
        SelectedColorHex = string.IsNullOrWhiteSpace(note.ColorHex) ? "#95948E" : note.ColorHex;
        MaintenanceIntervalDays = note.MaintenanceIntervalDays;
        MaintenanceNextCheckAt = note.NextCheckAt;

        TitleBox.Text = note.Title;

        // Category dropdown: Uncategorized + full category paths (Turkish A-Z)
        var trComparer = StringComparer.Create(new CultureInfo("tr-TR"), ignoreCase: true);
        var catMap = allCategories.ToDictionary(c => c.Id);
        var options = new List<CategoryOption>
        {
            new() { CategoryId = null, DisplayName = "Kategorize Edilmemiş" }
        };
        foreach (var c in allCategories.OrderBy(x => AjandaRepository.BuildCategoryPath(x.Id, catMap), trComparer))
        {
            options.Add(new CategoryOption
            {
                CategoryId = c.Id,
                DisplayName = AjandaRepository.BuildCategoryPath(c.Id, catMap)
            });
        }
        CategoryCombo.ItemsSource = options;
        CategoryCombo.SelectedItem = options.FirstOrDefault(o => o.CategoryId == note.CategoryId) ?? options[0];

        StatusCombo.ItemsSource = Enum.GetValues(typeof(ItemStatus));
        StatusCombo.SelectedItem = note.Status;

        DueDatePicker.SelectedDate = note.DueDate;
        IsTaskCheck.IsChecked = note.IsTask;
        IsTaskCompletedCheck.IsChecked = note.IsTaskCompleted;
        IsTaskCompletedCheck.IsEnabled = note.IsTask;
        IsPinnedCheck.IsChecked = note.IsPinned;

        UpdatePreview();
        UpdateMaintenanceButtonText();
        Loaded += (_, _) => { TitleBox.Focus(); TitleBox.SelectAll(); };
    }

    private void UpdatePreview()
    {
        IconPreview.Data = IconCatalog.GetGeometry(SelectedIconKey);
        try
        {
            IconPreview.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(SelectedColorHex));
        }
        catch
        {
            IconPreview.Stroke = System.Windows.Media.Brushes.Orange;
        }
    }

    private void UpdateMaintenanceButtonText()
    {
        MaintenanceBtn.Content = MaintenanceNextCheckAt.HasValue
            ? $"Bakım Kontrolü: {MaintenanceNextCheckAt.Value:dd.MM.yyyy}"
            : "Bakım Hatırlatıcısı Ayarla...";
    }

    private void PickIcon_Click(object sender, RoutedEventArgs e)
    {
        var picker = new IconPickerDialog(SelectedIconKey, SelectedColorHex) { Owner = this };
        if (picker.ShowDialog() == true)
        {
            SelectedIconKey = picker.SelectedIconKey;
            SelectedColorHex = picker.SelectedColorHex;
            UpdatePreview();
        }
    }

    private void StatusCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsTaskCompletedCheck == null || IsTaskCheck == null) return;
        if (SelectedStatus == ItemStatus.Completed && IsTaskCheck.IsChecked == true)
            IsTaskCompletedCheck.IsChecked = true;
    }

    private void IsTaskCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (IsTaskCompletedCheck == null) return;
        IsTaskCompletedCheck.IsEnabled = IsTaskCheck.IsChecked == true;
        if (IsTaskCheck.IsChecked != true)
            IsTaskCompletedCheck.IsChecked = false;
    }

    private void ClearDate_Click(object sender, RoutedEventArgs e) => DueDatePicker.SelectedDate = null;

    private void Maintenance_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new MaintenanceDialog(
            string.IsNullOrWhiteSpace(TitleBox.Text) ? "Bu Not" : TitleBox.Text.Trim(),
            MaintenanceIntervalDays,
            MaintenanceNextCheckAt)
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true)
        {
            MaintenanceIntervalDays = dlg.IntervalDays;
            MaintenanceNextCheckAt = dlg.NextCheckDate;
            StatusCombo.SelectedItem = ItemStatus.Completed;
            UpdateMaintenanceButtonText();
        }
    }

    private void ExportMarkdown_Click(object sender, RoutedEventArgs e)
    {
        ResultAction = NoteSettingsDialogAction.ExportMarkdown;
        DialogResult = true;
        Close();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var title = string.IsNullOrWhiteSpace(TitleBox.Text) ? "Bu not" : TitleBox.Text.Trim();
        var confirm = System.Windows.MessageBox.Show(
            $"\"{title}\" çöp kutusuna taşınsın mı?\n(30 gün boyunca Çöp Kutusu'ndan geri yükleyebilirsin.)",
            "Çöp Kutusuna Taşı", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        ResultAction = NoteSettingsDialogAction.MoveToTrash;
        DialogResult = true;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            System.Windows.MessageBox.Show("Not adı boş olamaz.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_initialStatus != ItemStatus.Completed && SelectedStatus == ItemStatus.Completed && !MaintenanceNextCheckAt.HasValue)
        {
            ConfigureMaintenanceAfterSave = true;
        }

        ResultAction = NoteSettingsDialogAction.Save;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        ResultAction = NoteSettingsDialogAction.Cancel;
        DialogResult = false;
        Close();
    }
}
