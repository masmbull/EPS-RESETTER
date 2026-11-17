using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace EpsonResetter.App.Views;

public partial class UsersView : UserControl
{
    private ViewModels.UsersViewModel? _vm;

    public UsersView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _vm = e.NewValue as ViewModels.UsersViewModel;

        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The view model clears EditorPassword after a save; keep the PasswordBox in sync.
        if (e.PropertyName == nameof(ViewModels.UsersViewModel.EditorPassword)
            && string.IsNullOrEmpty(_vm?.EditorPassword)
            && PasswordBox.Password.Length > 0)
        {
            PasswordBox.Clear();
        }
    }

    private void PasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null && sender is PasswordBox box)
        {
            _vm.EditorPassword = box.Password;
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
            RevealBox.Text = _vm.EditorPassword;
            RevealBox.Visibility = Visibility.Visible;
            PasswordBox.Visibility = Visibility.Collapsed;
            RevealBox.Focus();
            RevealBox.CaretIndex = RevealBox.Text.Length;
        }
        else
        {
            PasswordBox.Visibility = Visibility.Visible;
            RevealBox.Visibility = Visibility.Collapsed;
            PasswordBox.Focus();
        }
    }
}
