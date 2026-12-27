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

    private System.Windows.Point _dragStartMouse;
    private double _dragStartX;
    private double _dragStartY;
    private double _dragStartW;
    private double _dragStartH;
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

    private double GetActualBlockHeight(NoteBlockViewModel block)
    {
        if (block.BlockHeight > 0) return block.BlockHeight;
        if (BlocksItemsControl.ItemContainerGenerator.ContainerFromItem(block) is FrameworkElement container &&
            container.ActualHeight >= NoteBlockViewModel.MinBlockHeight)
        {
            return container.ActualHeight;
        }
        return block.EstimateHeight();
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

    private void ApplyMoveSmartSnapWithCollision(NoteBlockViewModel moving, double rawX, double rawY)
    {
        if (EditorVm == null) return;
        double w = moving.BlockWidth;
        double movingH = GetActualBlockHeight(moving);
        double gap = NoteEditorViewModel.MinBlockGap;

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
            guideY2 = Math.Max(rawY + movingH, EditorVm.CanvasHeight);
        }
        if (Math.Abs(rawY - 24.0) <= SnapThreshold)
        {
            bestDy = Math.Abs(rawY - 24.0);
            bestY = 24.0;
            guideY = 24.0;
            guideX1 = 0;
            guideX2 = Math.Max(rawX + w, EditorVm.CanvasWidth);
        }

        foreach (var other in EditorVm.Blocks)
        {
            if (ReferenceEquals(other, moving)) continue;
            double ox = other.PosX;
            double oy = other.PosY;
            double ow = other.BlockWidth;
            double oh = GetActualBlockHeight(other);

            double[] xTargets = { ox, ox + ow - w, ox + ow + gap, ox - w - gap, ox + (ow - w) / 2.0 };
            double[] xLines = { ox, ox + ow, ox + ow + gap, ox - gap, ox + ow / 2.0 };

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

            double[] yTargets = { oy, oy + oh - movingH, oy + oh + gap, oy - movingH - gap, oy + (oh - movingH) / 2.0 };
            double[] yLines = { oy, oy + oh, oy + oh + gap, oy - gap, oy + oh / 2.0 };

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

        // Enforce strict ZERO-OVERLAP against all other blocks
        var (safeX, safeY) = EditorVm.FindNonOverlappingMovePosition(moving, bestX, bestY, GetActualBlockHeight);

        _snappedX = guideX.HasValue && Math.Abs(safeX - bestX) < 1.0;
        _snappedY = guideY.HasValue && Math.Abs(safeY - bestY) < 1.0;

        moving.PosX = safeX;
        moving.PosY = safeY;

        if (_snappedX && guideX.HasValue) ShowVerticalGuide(guideX.Value, guideY1, guideY2);
        else VerticalGuideLine.Visibility = Visibility.Collapsed;

        if (_snappedY && guideY.HasValue) ShowHorizontalGuide(guideY.Value, guideX1, guideX2);
        else HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void ApplyResizeSmartSnapWithCollision(NoteBlockViewModel resizing, double rawW, double? rawH)
    {
        if (EditorVm == null) return;
        double gap = NoteEditorViewModel.MinBlockGap;
        double currentH = GetActualBlockHeight(resizing);
        double bestW = Math.Clamp(rawW, NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
        double? guideX = null;
        double guideY1 = resizing.PosY, guideY2 = resizing.PosY + (rawH ?? currentH);

        double? bestH = rawH.HasValue ? Math.Clamp(rawH.Value, NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight) : null;
        double? guideY = null;
        double guideX1 = resizing.PosX, guideX2 = resizing.PosX + bestW;

        double bestDx = SnapThreshold + 1;
        double bestDy = SnapThreshold + 1;

        foreach (var other in EditorVm.Blocks)
        {
            if (ReferenceEquals(other, resizing)) continue;
            double ox = other.PosX;
            double oy = other.PosY;
            double ow = other.BlockWidth;
            double oh = GetActualBlockHeight(other);

            double candidateRight = resizing.PosX + bestW;
            foreach (var targetRight in new[] { ox + ow, ox - gap })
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
                        guideY2 = Math.Max(resizing.PosY + (bestH ?? currentH), oy + oh);
                    }
                }
            }

            if (bestH.HasValue)
            {
                double candidateBottom = resizing.PosY + bestH.Value;
                foreach (var targetBottom in new[] { oy + oh, oy - gap })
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

        // Enforce strict ZERO-OVERLAP while resizing
        var (safeW, safeH) = EditorVm.ClampNonOverlappingResize(resizing, bestW, bestH ?? currentH, GetActualBlockHeight);
        resizing.BlockWidth = safeW;
        if (bestH.HasValue) resizing.BlockHeight = safeH;

        if (guideX.HasValue && Math.Abs(safeW - bestW) < 1.0) ShowVerticalGuide(guideX.Value, guideY1, guideY2);
        else VerticalGuideLine.Visibility = Visibility.Collapsed;

        if (guideY.HasValue && bestH.HasValue && Math.Abs(safeH - bestH.Value) < 1.0) ShowHorizontalGuide(guideY.Value, guideX1, guideX2);
        else HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    #endregion

    private void BlockMoveThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            EditorVm?.BringBlockToFront(block);
            _dragStartMouse = Mouse.GetPosition(CanvasSurfaceGrid);
            _dragStartX = block.PosX;
            _dragStartY = block.PosY;
            _snappedX = false;
            _snappedY = false;
            ShowDragGrid(true);
        }
    }

    private void BlockMoveThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            var cur = Mouse.GetPosition(CanvasSurfaceGrid);
            double rawX = Math.Max(4, _dragStartX + (cur.X - _dragStartMouse.X));
            double rawY = Math.Max(4, _dragStartY + (cur.Y - _dragStartMouse.Y));
            ApplyMoveSmartSnapWithCollision(block, rawX, rawY);
        }
    }

    private void BlockMoveThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block && EditorVm != null)
        {
            double targetX = _snappedX ? block.PosX : Math.Max(4, Math.Round(block.PosX / 4.0) * 4.0);
            double targetY = _snappedY ? block.PosY : Math.Max(4, Math.Round(block.PosY / 4.0) * 4.0);
            var (safeX, safeY) = EditorVm.FindNonOverlappingMovePosition(block, targetX, targetY, GetActualBlockHeight);
            block.PosX = safeX;
            block.PosY = safeY;
            EditorVm.EnsureBlockNotOverlapping(block, GetActualBlockHeight);
            ShowDragGrid(false);
            EditorVm.CommitBlockLayoutChange();
        }
    }

    private void BlockResizeThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            EditorVm?.BringBlockToFront(block);
            _dragStartMouse = Mouse.GetPosition(CanvasSurfaceGrid);
            _dragStartW = block.BlockWidth;
            _dragStartH = GetActualBlockHeight(block);
            ShowDragGrid(true);
        }
    }

    private void BlockResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            var cur = Mouse.GetPosition(CanvasSurfaceGrid);
            double rawW = Math.Clamp(_dragStartW + (cur.X - _dragStartMouse.X), NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
            ApplyResizeSmartSnapWithCollision(block, rawW, null);
        }
    }

    private void BlockResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            var cur = Mouse.GetPosition(CanvasSurfaceGrid);
            double rawH = Math.Clamp(_dragStartH + (cur.Y - _dragStartMouse.Y), NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight);
            ApplyResizeSmartSnapWithCollision(block, block.BlockWidth, rawH);
        }
    }

    private void BlockResizeCorner_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block)
        {
            var cur = Mouse.GetPosition(CanvasSurfaceGrid);
            double rawW = Math.Clamp(_dragStartW + (cur.X - _dragStartMouse.X), NoteBlockViewModel.MinBlockWidth, NoteBlockViewModel.MaxBlockWidth);
            double rawH = Math.Clamp(_dragStartH + (cur.Y - _dragStartMouse.Y), NoteBlockViewModel.MinBlockHeight, NoteBlockViewModel.MaxBlockHeight);
            ApplyResizeSmartSnapWithCollision(block, rawW, rawH);
        }
    }

    private void BlockResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        ShowDragGrid(false);
        EditorVm?.CommitBlockLayoutChange();
    }

    private void BlockResizeResetHeight_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is NoteBlockViewModel block && EditorVm != null)
        {
            block.BlockHeight = 0; // Back to Auto height
            EditorVm.EnsureBlockNotOverlapping(block, GetActualBlockHeight);
            EditorVm.CommitBlockLayoutChange();
            e.Handled = true;
        }
    }
}
