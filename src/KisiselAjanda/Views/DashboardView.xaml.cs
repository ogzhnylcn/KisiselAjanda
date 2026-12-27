using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KisiselAjanda.Models;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Views;

public partial class DashboardView : System.Windows.Controls.UserControl
{
    private double _dragAccX;
    private double _dragAccY;
    private double _resizeAccW;
    private double _resizeAccH;

    public DashboardView()
    {
        InitializeComponent();
    }

    private DashboardViewModel? Vm => DataContext as DashboardViewModel;

    private void DashboardScroll_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Vm == null) return;
        // Account for StackPanel horizontal padding (26 + 26 = 52)
        var usable = Math.Max(640, DashboardScroll.ViewportWidth - 52);
        Vm.UpdateViewportWidth(usable);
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

    private void WidgetMove_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;
        Vm.BringWidgetToFront(w);
        _dragAccX = w.PixelLeft;
        _dragAccY = w.PosY;
    }

    private void WidgetMove_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;

        var colW = Vm.CanvasViewportWidth / DashboardWidgetState.TotalColumns;
        _dragAccX = Math.Clamp(_dragAccX + e.HorizontalChange, 0, Vm.CanvasViewportWidth - w.PixelWidth);
        _dragAccY = Math.Max(0, _dragAccY + e.VerticalChange);

        int snappedCol = (int)Math.Round(_dragAccX / colW);
        double snappedY = Math.Round(_dragAccY / DashboardWidgetState.VerticalSnap) * DashboardWidgetState.VerticalSnap;

        w.Column = snappedCol;
        w.PosY = snappedY;
        Vm.RecalculateWidgetBounds();
    }

    private void WidgetMove_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        Vm?.SaveLayoutToSettings();
    }

    private void WidgetResize_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;
        Vm.BringWidgetToFront(w);
        _resizeAccW = w.PixelWidth + 12;
        _resizeAccH = w.Height;
    }

    private void WidgetResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null) return;

        var colW = Vm.CanvasViewportWidth / DashboardWidgetState.TotalColumns;
        _resizeAccW = Math.Clamp(_resizeAccW + e.HorizontalChange, colW * DashboardWidgetState.MinColumnSpan, Vm.CanvasViewportWidth - w.PixelLeft);
        int maxSpan = DashboardWidgetState.TotalColumns - w.Column;
        int newSpan = Math.Clamp((int)Math.Round(_resizeAccW / colW), DashboardWidgetState.MinColumnSpan, maxSpan);
        w.ColumnSpan = newSpan;
        Vm.RecalculateWidgetBounds();
    }

    private void WidgetResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (Vm == null || sender is not FrameworkElement fe || fe.Tag is not string id) return;
        var w = Vm.GetWidget(id);
        if (w == null || w.IsCollapsed) return;

        _resizeAccH = Math.Clamp(_resizeAccH + e.VerticalChange, DashboardWidgetState.MinHeight, DashboardWidgetState.MaxHeight);
        w.Height = Math.Round(_resizeAccH / DashboardWidgetState.VerticalSnap) * DashboardWidgetState.VerticalSnap;
        Vm.RecalculateWidgetBounds();
    }

    private void WidgetResizeCorner_DragDelta(object sender, DragDeltaEventArgs e)
    {
        WidgetResizeRight_DragDelta(sender, e);
        WidgetResizeBottom_DragDelta(sender, e);
    }

    private void WidgetResize_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        Vm?.SaveLayoutToSettings();
    }
}
