using System.Windows.Input;
using EpsonResetter.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace EpsonResetter.App.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    private readonly AppServices _services;
    private readonly IDialogService _dialogs;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _message = string.Empty;

    public ICommand LoginCommand { get; }

    public LoginViewModel(AppServices services, IDialogService dialogs)
    {
        _services = services;
        _dialogs = dialogs;
        LoginCommand = new RelayCommand(async () => await LoginAsync(), () => !IsBusy);
    }

    private async Task LoginAsync()
    {
        if (string.IsNullOrWhiteSpace(Username))
        {
            Message = "Username is required.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            Message = "Password is required.";
            return;
        }

        IsBusy = true;
        Message = string.Empty;

        try
        {
            var account = await _services.Users.ValidateCredentialsAsync(Username.Trim(), Password).ConfigureAwait(true);
            if (account is not null)
            {
                _services.SetAuthenticated(true);
                OnLoginSucceeded?.Invoke();
            }
            else
            {
                Message = "Invalid username or password, or the account is disabled.";
            }
        }
        catch (Exception ex)
        {
            Message = "Login failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Action? OnLoginSucceeded { get; set; }

    public void Clear()
    {
        Username = string.Empty;
        Password = string.Empty;
        Message = string.Empty;
        IsBusy = false;
    }
}
