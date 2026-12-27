using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KisiselAjanda.Services;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Controls;

public partial class CodeBlockControl : System.Windows.Controls.UserControl
{
    private bool _isEditing;
    private bool _isUpdatingUi;

    public CodeBlockControl()
    {
        InitializeComponent();
        LangCombo.ItemsSource = SyntaxHighlighter.SupportedLanguages;
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => ThemeManager.ThemeChanged += OnThemeChanged;
        Unloaded += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(KisiselAjanda.Models.AppThemeMode _) => RefreshHighlight();

    private NoteBlockViewModel? BlockVm => DataContext as NoteBlockViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        SyncFromVm();
    }

    private void SyncFromVm()
    {
        var vm = BlockVm;
        if (vm == null) return;
        _isUpdatingUi = true;
        try
        {
            LangCombo.SelectedItem = SyntaxHighlighter.SupportedLanguages.Contains(vm.Language)
                ? vm.Language
                : "csharp";
            CodeEditorBox.Text = vm.Content;
            RefreshHighlight();
            if (string.IsNullOrWhiteSpace(vm.Content))
                SetEditMode(true);
            else
                SetEditMode(false);
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void RefreshHighlight()
    {
        var vm = BlockVm;
        if (vm == null) return;
        var text = string.IsNullOrEmpty(vm.Content) ? "// Kod yazmak için 'Düzenle'ye tıkla veya çift tıkla..." : vm.Content;
        HighlightViewer.Document = SyntaxHighlighter.BuildHighlightedDocument(text, vm.Language);
    }

    private void SetEditMode(bool editing)
    {
        _isEditing = editing;
        CodeEditorBox.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        HighlightViewer.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        ModeToggleBtn.Content = editing ? "Renklendir ✓" : "Düzenle";
        if (editing)
        {
            CodeEditorBox.Focus();
            CodeEditorBox.CaretIndex = CodeEditorBox.Text.Length;
        }
        else
        {
            RefreshHighlight();
        }
    }

    private void ToggleEditMode_Click(object sender, RoutedEventArgs e) => SetEditMode(!_isEditing);

    private void HighlightViewer_DoubleClick(object sender, MouseButtonEventArgs e) => SetEditMode(true);

    private void CodeEditorBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUi || BlockVm == null) return;
        BlockVm.Content = CodeEditorBox.Text;
    }

    private void CodeEditorBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isEditing && BlockVm != null && !string.IsNullOrWhiteSpace(BlockVm.Content))
            SetEditMode(false);
    }

    private void LangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi || BlockVm == null) return;
        if (LangCombo.SelectedItem is string lang)
        {
            BlockVm.Language = lang;
            RefreshHighlight();
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (BlockVm == null) return;
        try
        {
            System.Windows.Clipboard.SetText(BlockVm.Content ?? string.Empty);
            CopyBtn.Content = "Kopyalandı ✓";
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
            timer.Tick += (_, _) =>
            {
                CopyBtn.Content = "Kopyala";
                timer.Stop();
            };
            timer.Start();
        }
        catch { }
    }
}
