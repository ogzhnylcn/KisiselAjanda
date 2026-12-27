using System.Windows;
using System.Windows.Media;
using KisiselAjanda.Models;
using KisiselAjanda.Services;

namespace KisiselAjanda.Controls;

public partial class CategoryDialog : Window
{
    public string CategoryName => NameBox.Text.Trim();
    public string SelectedIconKey { get; private set; } = "folder";
    public string SelectedColorHex { get; private set; } = "#D97757";

    public CategoryDialog(string title = "Yeni Kategori", string? parentName = null, CategoryItem? existing = null)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowMaximizeHelper.ApplyDwmTheme(this, ThemeManager.IsDark);
        Title = title;

        if (existing != null)
        {
            NameBox.Text = existing.Name;
            SelectedIconKey = existing.IconKey;
            SelectedColorHex = existing.ColorHex;
        }

        HintText.Text = string.IsNullOrWhiteSpace(parentName)
            ? "Kök dizinde yeni kategori oluşturulacak."
            : $"Üst kategori: {parentName}";

        UpdatePreview();
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    private void UpdatePreview()
    {
        IconPreview.Data = IconCatalog.GetGeometry(SelectedIconKey);
        IconPreview.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(SelectedColorHex));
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

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            System.Windows.MessageBox.Show("Lütfen bir kategori adı girin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
