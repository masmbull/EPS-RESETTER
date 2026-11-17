using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace EpsonResetter.App.Views;

public partial class LoginView : UserControl
{
    private ViewModels.LoginViewModel? _vm;

    public LoginView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Resources["Entrance.Storyboard"] is Storyboard entrance)
        {
            entrance.Begin(this);
        }

        if (Resources["LogoPulse.Storyboard"] is Storyboard pulse)
        {
            pulse.Begin(this);
        }

        if (Resources["Spinner.Storyboard"] is Storyboard spinner)
        {
            spinner.Begin(this);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _vm = e.NewValue as ViewModels.LoginViewModel;

        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModels.LoginViewModel.Message)
            && !string.IsNullOrEmpty(_vm?.Message)
            && Resources["ErrorShake.Storyboard"] is Storyboard shake)
        {
            shake.Begin(this, true);
        }
    }

    private void PasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null && sender is PasswordBox box)
        {
            _vm.Password = box.Password;
        }
    }

    private void RevealToggle_OnChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton toggle || _vm is null)
        {
            return;
        }

        if (toggle.IsChecked == true)
        {
            PasswordBox.Visibility = Visibility.Collapsed;
            RevealBox.Visibility = Visibility.Visible;
            RevealBox.Focus();
            RevealBox.CaretIndex = RevealBox.Text.Length;
        }
        else
        {
            PasswordBox.Password = _vm.Password;
            PasswordBox.Visibility = Visibility.Visible;
            RevealBox.Visibility = Visibility.Collapsed;
            PasswordBox.Focus();
        }
    }
}
