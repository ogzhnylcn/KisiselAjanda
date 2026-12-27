using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KisiselAjanda.Models;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Views;

public partial class DashboardView : System.Windows.Controls.UserControl
{
    private const double SnapThreshold = 8.0;

    private System.Windows.Point _dragStartMouse;
    private double _dragStartLeft;
    private double _dragStartTop;
    private double _dragStartWidth;
    private double _dragStartHeight;

    public DashboardView()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncCanvasWidth();
        DataContextChanged += (_, _) => Dispatcher.BeginInvoke(SyncCanvasWidth);
    }

    private DashboardViewModel? Vm => DataContext as DashboardViewModel;

    private void SyncCanvasWidth()
    {
        if (Vm == null) return;
        double width = DashboardStack.ActualWidth;
        if (width < 100 && DashboardScroll.ActualWidth > 100)
            width = Math.Min(1520, DashboardScroll.ActualWidth - 52);
        if (width >= 100)
            Vm.UpdateViewportWidth(width);
    }

    private void DashboardStack_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Vm == null) return;
        if (e.NewSize.Width >= 100)
            Vm.UpdateViewportWidth(e.NewSize.Width);
    }

    private void ActiveProjectTitle_Click(object sender, MouseButtonEventArgs e)
    {
        if (Vm?.IsEditMode == true) return;
        if (sender is FrameworkElement fe && fe.DataContext is DashboardProjectRow row && Vm != null)
            Vm.OpenProjectRowCommand.Execute(row);
    }

    private void MaintenanceTitle_Click(object sender, MouseButtonEventArgs e)
    {
        if (Vm?.IsEditMode == true) return;
        if (sender is FrameworkElement fe && fe.DataContext is MaintenanceDueItem item && Vm != null)
            Vm.OpenMaintenanceItemCommand.Execute(item);
    }

    private void PaymentsStat_Click(object sender, MouseButtonEventArgs e)
    {
        if (Vm?.IsEditMode == true) return;
        Vm?.OpenPaymentsTabCommand.Execute(null);
    }

    private void CompactPill_ExpandClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm == null || Vm.IsEditMode) return;
        if (sender is FrameworkElement fe && fe.Tag is string id)
        {
            Vm.ToggleWidgetCollapsed(id);
            e.Handled = true;
        }
    }

    private void Widget_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Vm == null || !Vm.IsEditMode) return;
        if (sender is FrameworkElement fe && fe.Tag is string id)
        {
            var w = Vm.GetWidget(id);
            if (w != null) Vm.BringWidgetToFront(w);
        }
    }

    #region Smart Magnetic Alignment Guides

    private void HideGuides()
    {
        VerticalGuideLine.Visibility = Visibility.Collapsed;
        HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void ShowVerticalGuide(double x, double y1, double y2)
    {
        VerticalGuideLine.X1 = x;
        VerticalGuideLine.X2 = x;
        VerticalGuideLine.Y1 = Math.Max(0, y1 - 8);
        VerticalGuideLine.Y2 = y2 + 8;
        VerticalGuideLine.Visibility = Visibility.Visible;
    }

    private void ShowHorizontalGuide(double y, double x1, double x2)
    {
        HorizontalGuideLine.Y1 = y;
        HorizontalGuideLine.Y2 = y;
        HorizontalGuideLine.X1 = Math.Max(0, x1 - 8);
        HorizontalGuideLine.X2 = x2 + 8;
        HorizontalGuideLine.Visibility = Visibility.Visible;
    }

    #endregion

    #region Smooth Zero-Jitter Drag & Resize (Stationary Canvas Coordinate Tracking)

    private void WidgetMove_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;

        Vm.BringWidgetToFront(w);
        _dragStartMouse = Mouse.GetPosition(DashboardCanvas);
        _dragStartLeft = w.PixelLeft;
        _dragStartTop = w.PosY;
        _dragStartWidth = w.PixelWidth;
        _dragStartHeight = w.RenderHeight;
    }

    private void WidgetMove_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;

        var cur = Mouse.GetPosition(DashboardCanvas);
        var cw = Vm.CanvasViewportWidth;
        var maxLeft = Math.Max(0, cw - w.PixelWidth);

        double rawX = Math.Clamp(_dragStartLeft + (cur.X - _dragStartMouse.X), 0, maxLeft);
        double rawY = Math.Max(0, _dragStartTop + (cur.Y - _dragStartMouse.Y));
        double bw = w.PixelWidth;
        double bh = w.RenderHeight;

        double bestX = rawX;
        double bestDx = SnapThreshold + 1;
        double? guideX = null;
        double guideY1 = rawY, guideY2 = rawY + bh;

        double bestY = rawY;
        double bestDy = SnapThreshold + 1;
        double? guideY = null;
        double guideX1 = rawX, guideX2 = rawX + bw;

        // Snap to canvas outer edges (0, right edge, top 0)
        if (Math.Abs(rawX) <= SnapThreshold)
        {
            bestDx = Math.Abs(rawX);
            bestX = 0;
            guideX = 0;
            guideY1 = 0;
            guideY2 = Vm.CanvasHeight;
        }
        double rightEdgeLeft = Math.Max(0, cw - bw);
        if (Math.Abs(rawX - rightEdgeLeft) <= SnapThreshold && Math.Abs(rawX - rightEdgeLeft) < bestDx)
        {
            bestDx = Math.Abs(rawX - rightEdgeLeft);
            bestX = rightEdgeLeft;
            guideX = cw;
            guideY1 = 0;
            guideY2 = Vm.CanvasHeight;
        }
        if (Math.Abs(rawY) <= SnapThreshold)
        {
            bestDy = Math.Abs(rawY);
            bestY = 0;
            guideY = 0;
            guideX1 = 0;
            guideX2 = cw;
        }

        // Magnetic alignment against other visible cards
        foreach (var other in Vm.AllWidgets)
        {
            if (ReferenceEquals(other, w) || !other.IsVisible) continue;
            double ox = other.PixelLeft;
            double oy = other.PosY;
            double ow = other.PixelWidth;
            double oh = other.RenderHeight;
            double g = DashboardViewModel.WidgetGapX;
            double gy = DashboardViewModel.WidgetGapY;

            double[] xTargets = { ox, ox + ow - bw, ox + ow + g, ox - bw - g };
            double[] xLines = { ox, ox + ow, ox + ow + g, ox - g };
            for (int i = 0; i < xTargets.Length; i++)
            {
                double d = Math.Abs(rawX - xTargets[i]);
                if (d <= SnapThreshold && d < bestDx && xTargets[i] >= 0 && xTargets[i] <= maxLeft)
                {
                    bestDx = d;
                    bestX = xTargets[i];
                    guideX = xLines[i];
                    guideY1 = Math.Min(rawY, oy);
                    guideY2 = Math.Max(rawY + bh, oy + oh);
                }
            }

            double[] yTargets = { oy, oy + oh - bh, oy + oh + gy, oy - bh - gy };
            double[] yLines = { oy, oy + oh, oy + oh + gy, oy - gy };
            for (int i = 0; i < yTargets.Length; i++)
            {
                double d = Math.Abs(rawY - yTargets[i]);
                if (d <= SnapThreshold && d < bestDy && yTargets[i] >= 0)
                {
                    bestDy = d;
                    bestY = yTargets[i];
                    guideY = yLines[i];
                    guideX1 = Math.Min(rawX, ox);
                    guideX2 = Math.Max(rawX + bw, ox + ow);
                }
            }
        }

        // Enforce strict ZERO-OVERLAP against all other visible Dashboard cards
        var (safeX, safeY) = Vm.FindNonOverlappingMovePosition(w, bestX, bestY);

        w.SetPixelPosition(safeX, cw);
        w.PosY = safeY;
        Vm.UpdateCanvasHeight();

        if (guideX.HasValue && Math.Abs(safeX - bestX) < 1.0) ShowVerticalGuide(guideX.Value, guideY1, guideY2);
        else VerticalGuideLine.Visibility = Visibility.Collapsed;

        if (guideY.HasValue && Math.Abs(safeY - bestY) < 1.0) ShowHorizontalGuide(guideY.Value, guideX1, guideX2);
        else HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void WidgetMove_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        HideGuides();
        Vm?.SaveLayoutToSettings();
    }

    private void WidgetResize_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;

        Vm.BringWidgetToFront(w);
        _dragStartMouse = Mouse.GetPosition(DashboardCanvas);
        _dragStartLeft = w.PixelLeft;
        _dragStartTop = w.PosY;
        _dragStartWidth = w.PixelWidth;
        _dragStartHeight = w.Height;
    }

    private void WidgetResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;

        var cur = Mouse.GetPosition(DashboardCanvas);
        ApplySmoothResize(w, _dragStartWidth + (cur.X - _dragStartMouse.X), null);
    }

    private void WidgetResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null || w.IsCollapsed) return;

        var cur = Mouse.GetPosition(DashboardCanvas);
        ApplySmoothResize(w, null, _dragStartHeight + (cur.Y - _dragStartMouse.Y));
    }

    private void WidgetResizeCorner_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;

        var cur = Mouse.GetPosition(DashboardCanvas);
        double? targetH = w.IsCollapsed ? null : _dragStartHeight + (cur.Y - _dragStartMouse.Y);
        ApplySmoothResize(w, _dragStartWidth + (cur.X - _dragStartMouse.X), targetH);
    }

    private void ApplySmoothResize(DashboardWidgetState w, double? rawW, double? rawH)
    {
        if (Vm == null) return;
        var cw = Vm.CanvasViewportWidth;
        var maxCardW = Math.Max(DashboardWidgetState.MinPixelWidth, cw - w.PixelLeft);

        double? guideX = null;
        double guideY1 = w.PosY, guideY2 = w.PosY + (rawH ?? w.RenderHeight);
        double? guideY = null;
        double guideX1 = w.PixelLeft, guideX2 = w.PixelLeft + (rawW ?? w.PixelWidth);

        double desiredW = rawW.HasValue ? Math.Clamp(rawW.Value, DashboardWidgetState.MinPixelWidth, maxCardW) : w.PixelWidth;
        double desiredH = rawH.HasValue ? Math.Clamp(rawH.Value, DashboardWidgetState.MinHeight, DashboardWidgetState.MaxHeight) : w.Height;

        if (rawW.HasValue)
        {
            double bestDx = SnapThreshold + 1;

            if (Math.Abs(desiredW - maxCardW) <= SnapThreshold)
            {
                bestDx = Math.Abs(desiredW - maxCardW);
                desiredW = maxCardW;
                guideX = w.PixelLeft + maxCardW;
                guideY1 = 0;
                guideY2 = Vm.CanvasHeight;
            }

            foreach (var other in Vm.AllWidgets)
            {
                if (ReferenceEquals(other, w) || !other.IsVisible) continue;
                double ox = other.PixelLeft;
                double oy = other.PosY;
                double ow = other.PixelWidth;
                double oh = other.RenderHeight;

                double candRight = w.PixelLeft + desiredW;
                foreach (var targetRight in new[] { ox + ow, ox - DashboardViewModel.WidgetGapX })
                {
                    double d = Math.Abs(candRight - targetRight);
                    var snappedW = targetRight - w.PixelLeft;
                    if (d <= SnapThreshold && d < bestDx && snappedW >= DashboardWidgetState.MinPixelWidth && snappedW <= maxCardW)
                    {
                        bestDx = d;
                        desiredW = snappedW;
                        guideX = targetRight;
                        guideY1 = Math.Min(w.PosY, oy);
                        guideY2 = Math.Max(w.PosY + desiredH, oy + oh);
                    }
                }
            }
        }

        if (rawH.HasValue)
        {
            double bestDy = SnapThreshold + 1;

            foreach (var other in Vm.AllWidgets)
            {
                if (ReferenceEquals(other, w) || !other.IsVisible) continue;
                double ox = other.PixelLeft;
                double oy = other.PosY;
                double ow = other.PixelWidth;
                double oh = other.RenderHeight;

                double candBottom = w.PosY + desiredH;
                foreach (var targetBottom in new[] { oy + oh, oy - DashboardViewModel.WidgetGapY })
                {
                    double d = Math.Abs(candBottom - targetBottom);
                    var snappedH = targetBottom - w.PosY;
                    if (d <= SnapThreshold && d < bestDy && snappedH >= DashboardWidgetState.MinHeight && snappedH <= DashboardWidgetState.MaxHeight)
                    {
                        bestDy = d;
                        desiredH = snappedH;
                        guideY = targetBottom;
                        guideX1 = Math.Min(w.PixelLeft, ox);
                        guideX2 = Math.Max(w.PixelLeft + desiredW, ox + ow);
                    }
                }
            }
        }

        // Enforce strict ZERO-OVERLAP while resizing
        var (safeW, safeH) = Vm.ClampNonOverlappingResize(w, desiredW, rawH.HasValue ? desiredH : w.RenderHeight);
        if (rawW.HasValue) w.SetPixelWidth(safeW, cw);
        if (rawH.HasValue && !w.IsCollapsed) w.Height = safeH;

        Vm.UpdateCanvasHeight();

        if (guideX.HasValue && rawW.HasValue && Math.Abs(safeW - desiredW) < 1.0) ShowVerticalGuide(guideX.Value, guideY1, guideY2);
        else VerticalGuideLine.Visibility = Visibility.Collapsed;

        if (guideY.HasValue && rawH.HasValue && Math.Abs(safeH - desiredH) < 1.0) ShowHorizontalGuide(guideY.Value, guideX1, guideX2);
        else HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void WidgetResize_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        HideGuides();
        Vm?.SaveLayoutToSettings();
    }

    #endregion
}
