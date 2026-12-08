using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KisiselAjanda.Models;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Views;

public partial class DashboardView : System.Windows.Controls.UserControl
{
    public DashboardView()
    {
        InitializeComponent();
    }

    private void ActiveProjectTitle_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DashboardProjectRow row && DataContext is DashboardViewModel vm)
        {
            vm.OpenProjectRowCommand.Execute(row);
        }
    }

    private void MaintenanceTitle_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is MaintenanceDueItem item && DataContext is DashboardViewModel vm)
        {
            vm.OpenMaintenanceItemCommand.Execute(item);
        }
    }

    private void PaymentsStat_Click(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is DashboardViewModel vm)
        {
            vm.OpenPaymentsTabCommand.Execute(null);
        }
    }
}
