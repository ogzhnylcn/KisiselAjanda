using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Views;

public partial class NoteEditorView : System.Windows.Controls.UserControl
{
    private const double SnapThreshold = 8.0;

    private double _rawDragX;
    private double _rawDragY;
    private double _rawResizeW;
    private double _rawResizeH;
    private bool _snappedX;
    private bool _snappedY;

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

    private void TextBlockBox_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox tb && tb.DataContext is NoteBlockViewModel block)
        {
            block.LastCaretIndex = tb.CaretIndex;
        }
    }

    private void BlockCard_PreviewMouseDown(object sender, MouseButtonEventArgs e)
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

    #region Smart Alignment Guides (Revealed ONLY While Dragging or Resizing)

    private void ShowDragGrid(bool visible)
    {
        var anim = new DoubleAnimation(visible ? 0.9 : 0.0, TimeSpan.FromMilliseconds(visible ? 110 : 180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        DragGridLayer.BeginAnimation(OpacityProperty, anim);
        if (!visible)
            HideAlignmentGuides();
    }

    private void HideAlignmentGuides()
    {
        VerticalGuideLine.Visibility = Visibility.Collapsed;
        HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void ShowVerticalGuide(double x, double y1, double y2)
    {
        VerticalGuideLine.X1 = x;
        VerticalGuideLine.X2 = x;
        VerticalGuideLine.Y1 = Math.Max(0, y1 - 12);
        VerticalGuideLine.Y2 = y2 + 12;
        VerticalGuideLine.Visibility = Visibility.Visible;
    }

    private void ShowHorizontalGuide(double y, double x1, double x2)
    {
        HorizontalGuideLine.Y1 = y;
        HorizontalGuideLine.Y2 = y;
        HorizontalGuideLine.X1 = Math.Max(0, x1 - 12);
        HorizontalGuideLine.X2 = x2 + 12;
        HorizontalGuideLine.Visibility = Visibility.Visible;
    }

    private void ApplyMoveSmartSnap(NoteBlockViewModel moving, double rawX, double rawY, double movingH)
    {
        double w = moving.BlockWidth;
        double bestX = rawX;
        double bestDx = SnapThreshold + 1;
        double? guideX = null;
        double guideY1 = rawY, guideY2 = rawY + movingH;

        double bestY = rawY;
        double bestDy = SnapThreshold + 1;
        double? guideY = null;
        double guideX1 = rawX, guideX2 = rawX + w;

        // Margin guides at 24px
        if (Math.Abs(rawX - 24.0) <= SnapThreshold)
        {
            bestDx = Math.Abs(rawX - 24.0);
            bestX = 24.0;
            guideX = 24.0;
            guideY1 = 0;
            guideY2 = Math.Max(rawY + movingH, EditorVm?.CanvasHeight ?? 600);
        }
        if (Math.Abs(rawY - 24.0) <= SnapThreshold)
        {
            bestDy = Math.Abs(rawY - 24.0);
            bestY = 24.0;
            guideY = 24.0;
            guideX1 = 0;
            guideX2 = Math.Max(rawX + w, EditorVm?.CanvasWidth ?? 800);
        }

        if (EditorVm != null)
        {
            foreach (var other in EditorVm.Blocks)
            {
                if (ReferenceEquals(other, moving)) continue;
                double ox = other.PosX;
                double oy = other.PosY;
                double ow = other.BlockWidth;
                double oh = other.EstimateHeight();

                // Horizontal snap candidates: Left->Left, Right->Right, Left->Right+16, Right->Left-16, Center->Center
                double[] xTargets = { ox, ox + ow - w, ox + ow + 16, ox - w - 16, ox + (ow - w) / 2.0 };
                double[] xLines = { ox, ox + ow, ox + ow + 16, ox - 16, ox + ow / 2.0 };

                for (int i = 0; i < xTargets.Length; i++)
                {
                    double d = Math.Abs(rawX - xTargets[i]);
                    if (d <= SnapThreshold && d < bestDx)
                    {
                        bestDx = d;
                        bestX = Math.Max(4, xTargets[i]);
                        guideX = xLines[i];
                        guideY1 = Math.Min(rawY, oy);
                        guideY2 = Math.Max(rawY + movingH, oy + oh);
                    }
                }

                // Vertical snap candidates: Top->Top, Bottom->Bottom, Top->Bottom+16, Bottom->Top-16, Center->Center
                double[] yTargets = { oy, oy + oh - movingH, oy + oh + 16, oy - movingH - 16, oy + (oh - movingH) / 2.0 };
                double[] yLines = { oy, oy + oh, oy + oh + 16, oy - 16, oy + oh / 2.0 };

                for (int i = 0; i < yTargets.Length; i++)
                {
                    double d = Math.Abs(rawY - yTargets[i]);
                    if (d <= SnapThreshold && d < bestDy)
                    {
                        bestDy = d;
                        bestY = Math.Max(4, yTargets[i]);
                        guideY = yLines[i];
                        guideX1 = Math.Min(rawX, ox);
                        guideX2 = Math.Max(rawX + w, ox + ow);
                    }
                }
            }
        }

        _snappedX = guideX.HasValue;
        _snappedY = guideY.HasValue;

        moving.PosX = Math.Max(4, bestX);
        moving.PosY = Math.Max(4, bestY);

        if (guideX.HasValue) ShowVerticalGuide(guideX.Value, guideY1, guideY2);
        else VerticalGuideLine.Visibility = Visibility.Collapsed;

        if (guideY.HasValue) ShowHorizontalGuide(guideY.Value, guideX1, guideX2);
        else HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void ApplyResizeSmartSnap(NoteBlockViewModel resizing, double rawW, double? rawH)
    {
        double bestW = Math.Clamp(rawW, NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
        double? guideX = null;
        double guideY1 = resizing.PosY, guideY2 = resizing.PosY + (rawH ?? resizing.EstimateHeight());

        double? bestH = rawH.HasValue ? Math.Clamp(rawH.Value, NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight) : null;
        double? guideY = null;
        double guideX1 = resizing.PosX, guideX2 = resizing.PosX + bestW;

        if (EditorVm != null)
        {
            double bestDx = SnapThreshold + 1;
            double bestDy = SnapThreshold + 1;

            foreach (var other in EditorVm.Blocks)
            {
                if (ReferenceEquals(other, resizing)) continue;
                double ox = other.PosX;
                double oy = other.PosY;
                double ow = other.BlockWidth;
                double oh = other.EstimateHeight();

                // Align right edge to other's right edge or left edge
                double candidateRight = resizing.PosX + bestW;
                foreach (var targetRight in new[] { ox + ow, ox - 16 })
                {
                    double d = Math.Abs(candidateRight - targetRight);
                    if (d <= SnapThreshold && d < bestDx)
                    {
                        var snappedW = targetRight - resizing.PosX;
                        if (snappedW >= NoteBlockViewModel.MinBlockWidth && snappedW <= NoteBlockViewModel.MaxBlockWidth)
                        {
                            bestDx = d;
                            bestW = snappedW;
                            guideX = targetRight;
                            guideY1 = Math.Min(resizing.PosY, oy);
                            guideY2 = Math.Max(resizing.PosY + (bestH ?? resizing.EstimateHeight()), oy + oh);
                        }
                    }
                }

                if (bestH.HasValue)
                {
                    double candidateBottom = resizing.PosY + bestH.Value;
                    foreach (var targetBottom in new[] { oy + oh, oy - 16 })
                    {
                        double d = Math.Abs(candidateBottom - targetBottom);
                        if (d <= SnapThreshold && d < bestDy)
                        {
                            var snappedH = targetBottom - resizing.PosY;
                            if (snappedH >= NoteBlockViewModel.MinBlockHeight && snappedH <= NoteBlockViewModel.MaxBlockHeight)
                            {
                                bestDy = d;
                                bestH = snappedH;
                                guideY = targetBottom;
                                guideX1 = Math.Min(resizing.PosX, ox);
                                guideX2 = Math.Max(resizing.PosX + bestW, ox + ow);
                            }
                        }
                    }
                }
            }
        }

        resizing.BlockWidth = bestW;
        if (bestH.HasValue) resizing.BlockHeight = bestH.Value;

        if (guideX.HasValue) ShowVerticalGuide(guideX.Value, guideY1, guideY2);
        else VerticalGuideLine.Visibility = Visibility.Collapsed;

        if (guideY.HasValue) ShowHorizontalGuide(guideY.Value, guideX1, guideX2);
        else HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    #endregion

    private void BlockMoveThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            EditorVm?.BringBlockToFront(block);
            _rawDragX = block.PosX;
            _rawDragY = block.PosY;
            _snappedX = false;
            _snappedY = false;
            ShowDragGrid(true);
        }
    }

    private void BlockMoveThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            _rawDragX = Math.Max(4, _rawDragX + e.HorizontalChange);
            _rawDragY = Math.Max(4, _rawDragY + e.VerticalChange);
            double h = block.BlockHeight > 0 ? block.BlockHeight : FindCardActualHeight(fe);
            ApplyMoveSmartSnap(block, _rawDragX, _rawDragY, h);
        }
    }

    private void BlockMoveThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            if (!_snappedX)
                block.PosX = Math.Max(4, Math.Round(block.PosX / 8.0) * 8.0);
            if (!_snappedY)
                block.PosY = Math.Max(4, Math.Round(block.PosY / 8.0) * 8.0);
            ShowDragGrid(false);
            EditorVm?.CommitBlockLayoutChange();
        }
    }

    private void BlockResizeThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            EditorVm?.BringBlockToFront(block);
            _rawResizeW = block.BlockWidth;
            _rawResizeH = block.BlockHeight > 0 ? block.BlockHeight : FindCardActualHeight(fe);
            ShowDragGrid(true);
        }
    }

    private void BlockResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            _rawResizeW = Math.Clamp(_rawResizeW + e.HorizontalChange, NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
            ApplyResizeSmartSnap(block, _rawResizeW, null);
        }
    }

    private void BlockResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            _rawResizeH = Math.Clamp(_rawResizeH + e.VerticalChange, NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight);
            ApplyResizeSmartSnap(block, block.BlockWidth, _rawResizeH);
        }
    }

    private void BlockResizeCorner_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            _rawResizeW = Math.Clamp(_rawResizeW + e.HorizontalChange, NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
            _rawResizeH = Math.Clamp(_rawResizeH + e.VerticalChange, NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight);
            ApplyResizeSmartSnap(block, _rawResizeW, _rawResizeH);
        }
    }

    private void BlockResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        ShowDragGrid(false);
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
