using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KisiselAjanda.ViewModels;

namespace KisiselAjanda.Views;

public partial class SettingsView : System.Windows.Controls.UserControl
{
    private SettingsViewModel? _boundVm;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => AttachVm(DataContext as SettingsViewModel);
        DataContextChanged += (_, e) => AttachVm(e.NewValue as SettingsViewModel);
        Unloaded += (_, _) => DetachVm();
    }

    private void AttachVm(SettingsViewModel? vm)
    {
        if (ReferenceEquals(_boundVm, vm)) return;
        DetachVm();
        if (vm != null)
        {
            _boundVm = vm;
            _boundVm.PropertyChanged += OnVmPropertyChanged;
        }
    }

    private void DetachVm()
    {
        if (_boundVm != null)
        {
            _boundVm.PropertyChanged -= OnVmPropertyChanged;
            _boundVm = null;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.ActiveSettingsTab))
        {
            AnimateTabTransition();
        }
    }

    private void AnimateTabTransition()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0.2, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
        var slide = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease };

        if (SettingsTabHost.RenderTransform is not TranslateTransform tt || tt.IsFrozen)
        {
            tt = new TranslateTransform();
            SettingsTabHost.RenderTransform = tt;
        }

        SettingsTabHost.BeginAnimation(OpacityProperty, fade);
        tt.BeginAnimation(TranslateTransform.YProperty, slide);
    }
}
