using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KisiselAjanda.Services;

namespace KisiselAjanda.Controls;

public partial class IconPickerDialog : Window
{
    public string SelectedIconKey { get; private set; }
    public string SelectedColorHex { get; private set; }
    private string _activeGroup = "Tümü";

    public IconPickerDialog(string initialIconKey = "folder", string initialColorHex = "#D97757")
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowMaximizeHelper.ApplyDwmTheme(this, ThemeManager.IsDark);
        SelectedIconKey = string.IsNullOrWhiteSpace(initialIconKey) ? "folder" : initialIconKey;
        SelectedColorHex = string.IsNullOrWhiteSpace(initialColorHex) ? "#D97757" : initialColorHex;

        ColorItems.ItemsSource = IconCatalog.ColorPalette;
        GroupItems.ItemsSource = IconCatalog.Groups;
        RefreshIcons();
        UpdatePreview();
    }

    private void RefreshIcons()
    {
        IconsGrid.ItemsSource = IconCatalog.Filter(_activeGroup, SearchBox.Text).ToList();
    }

    private void UpdatePreview()
    {
        PreviewPath.Data = IconCatalog.GetGeometry(SelectedIconKey);
        try
        {
            PreviewPath.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(SelectedColorHex));
        }
        catch
        {
            PreviewPath.Stroke = System.Windows.Media.Brushes.Orange;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshIcons();

    private void GroupButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && b.Tag is string grp)
        {
            _activeGroup = grp;
            RefreshIcons();
        }
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && b.Tag is string hex)
        {
            SelectedColorHex = hex;
            UpdatePreview();
        }
    }

    private void IconButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && b.Tag is string key)
        {
            SelectedIconKey = key;
            UpdatePreview();
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
