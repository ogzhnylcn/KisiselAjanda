using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KisiselAjanda.Data;
using KisiselAjanda.Models;
using KisiselAjanda.Services;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda;

public partial class MainWindow : Window
{
    private readonly SettingsStore _settingsStore;
    private readonly AjandaRepository _repo;
    private System.Windows.Point _dragStartPoint;
    private TreeNodeViewModel? _draggedNode;
    private bool _allowRealClose;

    public MainViewModel ViewModel => (MainViewModel)DataContext;

    public MainWindow(MainViewModel viewModel, SettingsStore settingsStore, AjandaRepository repo)
    {
        InitializeComponent();
        WindowMaximizeHelper.Attach(this, ApplyMaximizedInset);
        _settingsStore = settingsStore;
        _repo = repo;
        DataContext = viewModel;
        viewModel.GetOwnerWindow = () => this;

        // Apply saved sidebar side (Left or Right) immediately
        ApplySidebarPosition(viewModel.SidebarPosition);

        // Initialize sidebar visibility immediately without flicker
        if (!viewModel.IsSidebarVisible)
        {
            SidebarContainer.Width = 0;
            SidebarContainer.Opacity = 0;
            SidebarContainer.Margin = new Thickness(0);
            SidebarContainer.Visibility = Visibility.Collapsed;
        }

        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsSidebarVisible))
            {
                AnimateSidebar(viewModel.IsSidebarVisible);
            }
            else if (e.PropertyName == nameof(MainViewModel.SidebarPosition))
            {
                ApplySidebarPosition(viewModel.SidebarPosition);
            }
            else if (e.PropertyName == nameof(MainViewModel.SelectedTab))
            {
                AnimateTabContent();
            }
        };

        StateChanged += (_, _) =>
        {
            MaxRestoreBtn.Content = WindowState == WindowState.Maximized ? "❐" : "☐";
            RootBorder.BorderThickness = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(1);
        };
    }

    private void ApplyMaximizedInset(Thickness inset)
    {
        RootBorder.Margin = inset;
        RootBorder.BorderThickness = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(1);
    }

    private void ApplySidebarPosition(SidebarPosition position)
    {
        if (position == SidebarPosition.Right)
        {
            Grid.SetColumn(SidebarContainer, 2);
            SidebarContainer.Margin = ViewModel.IsSidebarVisible ? new Thickness(10, 0, 0, 0) : new Thickness(0);
            ReopenSidebarButton.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
            ReopenSidebarButton.Margin = new Thickness(0, 10, 10, 0);
        }
        else
        {
            Grid.SetColumn(SidebarContainer, 0);
            SidebarContainer.Margin = ViewModel.IsSidebarVisible ? new Thickness(0, 0, 10, 0) : new Thickness(0);
            ReopenSidebarButton.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            ReopenSidebarButton.Margin = new Thickness(10, 10, 0, 0);
        }
    }

    private void RoundedPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is FrameworkElement fe && e.NewSize.Width > 0 && e.NewSize.Height > 0)
        {
            fe.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 10, 10);
        }
    }

    public void FocusSidebarSearch()
    {
        if (!ViewModel.IsSidebarVisible)
            ViewModel.IsSidebarVisible = true;

        Dispatcher.BeginInvoke(() =>
        {
            SidebarSearchBox.Focus();
            SidebarSearchBox.SelectAll();
        });
    }

    public void ForceClose()
    {
        _allowRealClose = true;
        Close();
    }

    public void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Flush any open note editor
        foreach (var tab in ViewModel.Tabs)
        {
            if (tab.Content is NoteEditorViewModel nvm)
                nvm.SaveImmediately();
        }

        if (!_allowRealClose && _settingsStore.Load().MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    #region Keyboard Shortcuts

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

        if (e.Key == Key.Escape && !string.IsNullOrEmpty(ViewModel.SidebarSearchQuery))
        {
            ViewModel.SidebarSearchQuery = string.Empty;
            e.Handled = true;
            return;
        }

        if (ctrl && !shift && (e.Key == Key.F || e.Key == Key.K))
        {
            FocusSidebarSearch();
            e.Handled = true;
        }
        else if (ctrl && !shift && e.Key == Key.B)
        {
            ViewModel.ToggleSidebarCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && !shift && e.Key == Key.W)
        {
            ViewModel.CloseActiveTabCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && shift && e.Key == Key.T)
        {
            ViewModel.ReopenClosedTabCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && !shift && e.Key == Key.N)
        {
            ViewModel.NewNoteCommand.Execute(null);
            e.Handled = true;
        }
    }

    #endregion

    #region Inline Search Box Events

    private void SidebarSearchBox_GotFocus(object sender, RoutedEventArgs e)
    {
        SidebarSearchBorder.SetResourceReference(Border.BorderBrushProperty, "AccentAmberBrush");
    }

    private void SidebarSearchBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SidebarSearchBorder.SetResourceReference(Border.BorderBrushProperty, "BorderCardBrush");
    }

    private void SidebarSearchBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ViewModel.SidebarSearchQuery = string.Empty;
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    #endregion

    #region Window Caption Controls

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    #endregion

    #region Chrome Tab Interactions & Smooth Animations

    private static CubicEase CreateEase() => new() { EasingMode = EasingMode.EaseOut };

    private static TranslateTransform EnsureMutableTransform(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
            return existing;
        var fresh = new TranslateTransform();
        element.RenderTransform = fresh;
        return fresh;
    }

    private void AnimateSidebar(bool open)
    {
        var duration = TimeSpan.FromMilliseconds(185);
        var ease = CreateEase();
        if (open)
        {
            SidebarContainer.Visibility = Visibility.Visible;
            SidebarContainer.Margin = ViewModel.SidebarPosition == SidebarPosition.Right
                ? new Thickness(10, 0, 0, 0)
                : new Thickness(0, 0, 10, 0);
            var widthAnim = new DoubleAnimation(SidebarContainer.ActualWidth, 276, duration) { EasingFunction = ease };
            var fadeAnim = new DoubleAnimation(SidebarContainer.Opacity, 1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
            SidebarContainer.BeginAnimation(WidthProperty, widthAnim);
            SidebarContainer.BeginAnimation(OpacityProperty, fadeAnim);
        }
        else
        {
            var widthAnim = new DoubleAnimation(SidebarContainer.ActualWidth, 0, duration) { EasingFunction = ease };
            widthAnim.Completed += (_, _) =>
            {
                if (!ViewModel.IsSidebarVisible)
                {
                    SidebarContainer.Visibility = Visibility.Collapsed;
                    SidebarContainer.Margin = new Thickness(0);
                }
            };
            var fadeAnim = new DoubleAnimation(SidebarContainer.Opacity, 0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
            SidebarContainer.BeginAnimation(WidthProperty, widthAnim);
            SidebarContainer.BeginAnimation(OpacityProperty, fadeAnim);
        }
    }

    private void AnimateTabContent()
    {
        var ease = CreateEase();
        var fade = new DoubleAnimation(0.55, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
        var slide = new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        MainTabContent.BeginAnimation(OpacityProperty, fade);
        EnsureMutableTransform(MainTabContent).BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void Tab_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Border bd && bd.DataContext is TabItemViewModel tab && !tab.IsPinnedTab)
        {
            var ease = CreateEase();
            var tt = EnsureMutableTransform(bd);
            bd.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-12, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }
    }

    private void AnimateAndCloseTab(Border? tabBorder, TabItemViewModel tab)
    {
        if (tab.IsPinnedTab) return;
        if (tabBorder == null)
        {
            ViewModel.CloseTabCommand.Execute(tab);
            return;
        }

        var ease = CreateEase();
        var tt = EnsureMutableTransform(tabBorder);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(110)) { EasingFunction = ease };
        fade.Completed += (_, _) => ViewModel.CloseTabCommand.Execute(tab);
        tabBorder.BeginAnimation(OpacityProperty, fade);
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 6, TimeSpan.FromMilliseconds(110)) { EasingFunction = ease });
    }

    private void TabCloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is DependencyObject dep && sender is FrameworkElement fe && fe.DataContext is TabItemViewModel tab)
        {
            var bd = FindAncestor<Border>(VisualTreeHelper.GetParent(dep));
            while (bd != null && bd.Name != "TabBd")
                bd = FindAncestor<Border>(VisualTreeHelper.GetParent(bd));
            AnimateAndCloseTab(bd, tab);
            e.Handled = true;
        }
    }

    private void Tab_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is TabItemViewModel tab)
            ViewModel.SelectedTab = tab;
    }

    private void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && sender is Border bd && bd.DataContext is TabItemViewModel tab)
        {
            AnimateAndCloseTab(bd, tab);
            e.Handled = true;
        }
    }

    #endregion

    #region Explorer Tree Interactions & Drag-Drop

    private void TreeNode_SingleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && FindAncestor<System.Windows.Controls.Primitives.ToggleButton>(dep) != null)
            return;

        if (sender is FrameworkElement fe && fe.DataContext is TreeNodeViewModel node)
        {
            if (node.IsCategory)
            {
                node.IsExpanded = !node.IsExpanded;
            }
            else
            {
                ViewModel.OpenNoteTab(node.Id);
            }
            e.Handled = true;
        }
    }

    private void TreeNode_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2 &&
            sender is FrameworkElement fe && fe.DataContext is TreeNodeViewModel node)
        {
            if (node.IsCategory && !node.IsVirtualGroup)
            {
                ViewModel.OpenCategoryTab(node.Id);
                e.Handled = true;
            }
        }
    }

    private void ExplorerTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        var candidate = FindDataContext<TreeNodeViewModel>(e.OriginalSource as DependencyObject);
        _draggedNode = candidate != null && !candidate.IsVirtualGroup ? candidate : null;
    }

    private void ExplorerTree_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedNode == null) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStartPoint.X) > 6 || Math.Abs(pos.Y - _dragStartPoint.Y) > 6)
        {
            var node = _draggedNode;
            _draggedNode = null;
            DragDrop.DoDragDrop(ExplorerTree, new System.Windows.DataObject("AjandaTreeNode", node), System.Windows.DragDropEffects.Move);
        }
    }

    private void ExplorerTree_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("AjandaTreeNode") ? System.Windows.DragDropEffects.Move : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void ExplorerTree_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("AjandaTreeNode")) return;
        if (e.Data.GetData("AjandaTreeNode") is not TreeNodeViewModel dragged) return;
        var target = FindDataContext<TreeNodeViewModel>(e.OriginalSource as DependencyObject);
        ViewModel.HandleTreeDrop(dragged, target);
        e.Handled = true;
    }

    private void TreeRoot_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("AjandaTreeNode")) return;
        if (e.Data.GetData("AjandaTreeNode") is TreeNodeViewModel dragged)
        {
            ViewModel.HandleTreeDrop(dragged, null);
            e.Handled = true;
        }
    }

    #endregion

    #region Tree & Pinned Context Menus

    private void TreeNode_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is TreeNodeViewModel node && fe.ContextMenu != null)
        {
            foreach (var item in fe.ContextMenu.Items)
            {
                if (item is System.Windows.Controls.MenuItem mi)
                {
                    var hdr = mi.Header?.ToString();
                    if (node.IsVirtualGroup)
                    {
                        mi.Visibility = hdr == "Yeni Not Ekle" ? Visibility.Visible : Visibility.Collapsed;
                    }
                    else
                    {
                        mi.Visibility = Visibility.Visible;
                        if (hdr == "Yeni Alt Kategori Ekle")
                            mi.Visibility = node.CanAddSubCategory ? Visibility.Visible : Visibility.Collapsed;
                        if (hdr == "Yeni Not Ekle")
                            mi.Visibility = node.IsCategory ? Visibility.Visible : Visibility.Collapsed;
                        if (hdr == "Düzenle")
                            mi.Visibility = node.IsCategory ? Visibility.Visible : Visibility.Collapsed;
                        if (hdr == "Sabitle")
                            mi.Visibility = node.IsPinned ? Visibility.Collapsed : Visibility.Visible;
                    }
                }
                else if (item is Separator sep)
                {
                    sep.Visibility = node.IsVirtualGroup ? Visibility.Collapsed : Visibility.Visible;
                }
            }
        }
    }

    private static TreeNodeViewModel? GetContextNode(object sender)
    {
        if (sender is System.Windows.Controls.MenuItem mi && mi.Parent is System.Windows.Controls.ContextMenu cm && cm.PlacementTarget is FrameworkElement fe)
            return fe.DataContext as TreeNodeViewModel;
        return null;
    }

    private static PinnedShortcutViewModel? GetContextPinned(object sender)
    {
        if (sender is System.Windows.Controls.MenuItem mi && mi.Parent is System.Windows.Controls.ContextMenu cm && cm.PlacementTarget is FrameworkElement fe)
            return fe.DataContext as PinnedShortcutViewModel;
        return null;
    }

    private void PinnedOpen_Click(object sender, RoutedEventArgs e)
    {
        var p = GetContextPinned(sender);
        if (p != null) ViewModel.OpenItem(p.Id, p.IsCategory);
    }

    private void PinnedUnpin_Click(object sender, RoutedEventArgs e)
    {
        var p = GetContextPinned(sender);
        if (p != null) ViewModel.UnpinItem(p.Id, p.IsCategory);
    }

    private void CtxNewNote_Click(object sender, RoutedEventArgs e)
    {
        var n = GetContextNode(sender);
        if (n == null) return;
        if (n.IsVirtualGroup) ViewModel.CreateNewNote(null);
        else ViewModel.CreateNewNote(n.IsCategory ? n.Id : n.ParentId);
    }

    private void CtxNewSubCat_Click(object sender, RoutedEventArgs e)
    {
        var n = GetContextNode(sender);
        if (n != null && n.IsCategory) ViewModel.ShowCategoryDialog(n.Id);
    }

    private void CtxPickIcon_Click(object sender, RoutedEventArgs e)
    {
        var n = GetContextNode(sender);
        if (n != null) ViewModel.ShowIconPickerDialog(n.Id, n.IsCategory);
    }

    private void CtxEdit_Click(object sender, RoutedEventArgs e)
    {
        var n = GetContextNode(sender);
        if (n != null && n.IsCategory)
        {
            var cat = _repo.GetCategoryById(n.Id);
            if (cat != null) ViewModel.ShowCategoryDialog(cat.ParentId, cat);
        }
    }

    private void CtxPin_Click(object sender, RoutedEventArgs e)
    {
        var n = GetContextNode(sender);
        if (n != null) ViewModel.PinNode(n);
    }

    private void CtxMaintenance_Click(object sender, RoutedEventArgs e)
    {
        var n = GetContextNode(sender);
        if (n != null) ViewModel.ShowMaintenanceDialog(n.Id, n.IsCategory);
    }

    private void CtxDelete_Click(object sender, RoutedEventArgs e)
    {
        var n = GetContextNode(sender);
        if (n != null) ViewModel.DeleteTreeNode(n);
    }

    #endregion

    private void SyncStatus_Click(object sender, MouseButtonEventArgs e) => ViewModel.OpenSettingsTab();

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private static T? FindDataContext<T>(DependencyObject? current) where T : class
    {
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.DataContext is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
