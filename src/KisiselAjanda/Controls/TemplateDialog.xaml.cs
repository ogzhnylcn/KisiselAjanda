using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using KisiselAjanda.Models;
using KisiselAjanda.Services;

namespace KisiselAjanda.Controls;

public partial class TemplateDialog : Window
{
    public NoteTemplate ResultTemplate { get; private set; } = new();
    private string _iconKey = "sparkles";
    private string _colorHex = "#F59E0B";

    public TemplateDialog()
    {
        InitializeComponent();
        StatusCombo.ItemsSource = Enum.GetValues(typeof(ItemStatus));
        StatusCombo.SelectedItem = ItemStatus.None;
        UpdatePreview();
        Loaded += (_, _) => NameBox.Focus();
    }

    private void UpdatePreview()
    {
        IconPreview.Data = IconCatalog.GetGeometry(_iconKey);
        IconPreview.Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_colorHex));
    }

    private void PickIcon_Click(object sender, RoutedEventArgs e)
    {
        var picker = new IconPickerDialog(_iconKey, _colorHex) { Owner = this };
        if (picker.ShowDialog() == true)
        {
            _iconKey = picker.SelectedIconKey;
            _colorHex = picker.SelectedColorHex;
            UpdatePreview();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            System.Windows.MessageBox.Show("Lütfen şablon adını girin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var blocks = new List<NoteBlock>();
        if (!string.IsNullOrWhiteSpace(BodyBox.Text))
        {
            blocks.Add(new NoteBlock { Type = BlockType.Text, Content = BodyBox.Text.Trim() });
        }

        var lines = ChecklistBox.Text
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();

        if (lines.Count > 0)
        {
            blocks.Add(new NoteBlock
            {
                Type = BlockType.Checklist,
                ChecklistItems = lines.Select(l => new ChecklistEntry { Text = l }).ToList()
            });
        }

        if (blocks.Count == 0)
            blocks.Add(new NoteBlock { Type = BlockType.Text, Content = "" });

        ResultTemplate = new NoteTemplate
        {
            Name = NameBox.Text.Trim(),
            Description = DescBox.Text.Trim(),
            IconKey = _iconKey,
            ColorHex = _colorHex,
            DefaultStatus = StatusCombo.SelectedItem is ItemStatus st ? st : ItemStatus.None,
            DefaultIsTask = IsTaskCheck.IsChecked == true,
            BlocksJson = JsonSerializer.Serialize(blocks),
            IsBuiltIn = false,
            SortOrder = 10
        };

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
