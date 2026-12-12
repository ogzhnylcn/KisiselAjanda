using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Views;

public partial class NoteEditorView : System.Windows.Controls.UserControl
{
    public NoteEditorView()
    {
        InitializeComponent();
    }

    private NoteEditorViewModel? EditorVm => DataContext as NoteEditorViewModel;

    private void NoteEditor_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (System.Windows.Clipboard.ContainsImage() && EditorVm != null)
            {
                if (EditorVm.TryPasteImageFromClipboard())
                {
                    e.Handled = true;
                }
            }
        }
    }

    private void BlockCard_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            EditorVm?.BringBlockToFront(block);
        }
    }

    private void BlockMoveThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            EditorVm?.BringBlockToFront(block);
        }
    }

    private void CanvasScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        EditorVm?.UpdateViewportSize(CanvasScrollViewer.ViewportWidth, CanvasScrollViewer.ViewportHeight);
    }

    private void CanvasScrollViewer_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void CanvasScrollViewer_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) return;
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files && files.Length > 0 && EditorVm != null)
        {
            var pos = e.GetPosition(CanvasScrollViewer);
            var canvasX = pos.X + CanvasScrollViewer.HorizontalOffset;
            var canvasY = pos.Y + CanvasScrollViewer.VerticalOffset;
            EditorVm.AttachDroppedFiles(files, canvasX, canvasY);
            e.Handled = true;
        }
    }

    private void PdfCard_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            block.OpenPdfCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void BlockMoveThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            block.PosX = Math.Max(4, block.PosX + e.HorizontalChange);
            block.PosY = Math.Max(4, block.PosY + e.VerticalChange);
        }
    }

    private void BlockMoveThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            // Light 4px alignment snap on release for crisp layouts
            block.PosX = Math.Max(4, Math.Round(block.PosX / 4.0) * 4.0);
            block.PosY = Math.Max(4, Math.Round(block.PosY / 4.0) * 4.0);
            EditorVm?.CommitBlockLayoutChange();
        }
    }

    private void BlockResizeThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            EditorVm?.BringBlockToFront(block);
        }
    }

    private void BlockResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            block.BlockWidth = Math.Clamp(block.BlockWidth + e.HorizontalChange, NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
        }
    }

    private void BlockResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            double currentH = block.BlockHeight > 0 ? block.BlockHeight : FindCardActualHeight(fe);
            block.BlockHeight = Math.Clamp(currentH + e.VerticalChange, NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight);
        }
    }

    private void BlockResizeCorner_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            block.BlockWidth = Math.Clamp(block.BlockWidth + e.HorizontalChange, NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
            double currentH = block.BlockHeight > 0 ? block.BlockHeight : FindCardActualHeight(fe);
            block.BlockHeight = Math.Clamp(currentH + e.VerticalChange, NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight);
        }
    }

    private void BlockResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        EditorVm?.CommitBlockLayoutChange();
    }

    private void BlockResizeResetHeight_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            block.BlockHeight = 0; // Back to Auto height
            EditorVm?.CommitBlockLayoutChange();
            e.Handled = true;
        }
    }

    private static double FindCardActualHeight(DependencyObject child)
    {
        var current = VisualTreeHelper.GetParent(child);
        while (current != null)
        {
            if (current is Grid g && g.DataContext is NoteBlockViewModel && g.ActualHeight > 50)
                return g.ActualHeight;
            current = VisualTreeHelper.GetParent(current);
        }
        return 160;
    }
}
