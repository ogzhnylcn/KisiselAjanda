using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Views;

public partial class CategoryView : System.Windows.Controls.UserControl
{
    public CategoryView()
    {
        InitializeComponent();
    }

    private void ChildItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is CategoryChildRow row && DataContext is CategoryViewModel vm)
        {
            vm.OpenChildCommand.Execute(row);
        }
    }
}
