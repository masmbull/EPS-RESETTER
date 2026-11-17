using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EpsonResetter.App.Services;
using EpsonResetter.Core.Models;
using Serilog;

namespace EpsonResetter.App.ViewModels;

public sealed partial class UsersViewModel : ViewModelBase, INavigationPage
{
    private const int MinimumPasswordLength = 6;

    private readonly AppServices _services;
    private readonly IDialogService _dialogs;

    public UsersViewModel(AppServices services, IDialogService dialogs)
    {
        _services = services;
        _dialogs = dialogs;
    }

    public string Title => "Users";

    public IReadOnlyList<string> Roles { get; } = new[] { "Administrator", "Operator" };

    public ObservableCollection<UserAccount> Users { get; } = new();

    [ObservableProperty]
    private UserAccount? _selectedUser;

    [ObservableProperty]
    private string _editorUsername = string.Empty;

    [ObservableProperty]
    private string _editorRole = "Operator";

    [ObservableProperty]
    private bool _editorIsActive = true;

    [ObservableProperty]
    private string _editorPassword = string.Empty;

    [ObservableProperty]
    private bool _isCreating = true;

    [ObservableProperty]
    private string _message = string.Empty;

    public Task ActivateAsync(object? parameter = null, CancellationToken cancellationToken = default) => LoadAsync();

    partial void OnSelectedUserChanged(UserAccount? value)
    {
        if (value is null)
        {
            return;
        }

        IsCreating = false;
        EditorUsername = value.Username;
        EditorRole = value.Role;
        EditorIsActive = value.IsActive;
        EditorPassword = string.Empty;
        Message = string.Empty;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;

        try
        {
            var selectedId = SelectedUser?.Id;
            var accounts = await _services.Users.ListAsync().ConfigureAwait(true);

            Users.Clear();
            foreach (var account in accounts)
            {
                Users.Add(account);
            }

            if (selectedId is not null)
            {
                SelectedUser = Users.FirstOrDefault(account => account.Id == selectedId);
            }

            if (SelectedUser is null)
            {
                StartNewAccount();
            }
        }
        catch (Exception exception)
        {
            Log.Error(exception, "User accounts could not be loaded.");
            SetError("User accounts could not be loaded: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void NewUser()
    {
        SelectedUser = null;
        StartNewAccount();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var username = EditorUsername.Trim();
        var role = EditorRole;
        var password = EditorPassword;

        if (string.IsNullOrWhiteSpace(username))
        {
            Message = "Username is required.";
            return;
        }

        var editing = IsCreating ? null : SelectedUser;

        if (Users.Any(account => account.Id != editing?.Id
                                 && string.Equals(account.Username, username, StringComparison.OrdinalIgnoreCase)))
        {
            Message = $"The username '{username}' is already in use.";
            return;
        }

        if (editing is null)
        {
            if (string.IsNullOrEmpty(password))
            {
                Message = "A password is required for a new account.";
                return;
            }

            if (password.Length < MinimumPasswordLength)
            {
                Message = $"Password must be at least {MinimumPasswordLength} characters.";
                return;
            }
        }
        else if (!string.IsNullOrEmpty(password) && password.Length < MinimumPasswordLength)
        {
            Message = $"Password must be at least {MinimumPasswordLength} characters.";
            return;
        }

        if (editing is not null && WouldRemoveLastAdministrator(editing, role, EditorIsActive))
        {
            Message = "At least one active administrator account is required.";
            return;
        }

        IsBusy = true;
        Message = string.Empty;

        try
        {
            if (editing is null)
            {
                var created = await _services.Users.CreateAsync(username, password, role, EditorIsActive).ConfigureAwait(true);
                await LoadAsync().ConfigureAwait(true);
                SelectedUser = Users.FirstOrDefault(account => account.Id == created.Id);
                Message = $"Account '{created.Username}' created.";
            }
            else
            {
                await _services.Users.UpdateAsync(editing.Id, role, EditorIsActive).ConfigureAwait(true);

                if (!string.IsNullOrEmpty(password))
                {
                    await _services.Users.SetPasswordAsync(editing.Id, password).ConfigureAwait(true);
                }

                await LoadAsync().ConfigureAwait(true);
                Message = $"Account '{editing.Username}' updated.";
            }
        }
        catch (Exception exception)
        {
            Log.Error(exception, "User account could not be saved.");
            SetError("User account could not be saved: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
            EditorPassword = string.Empty;
        }
    }

    [RelayCommand]
    private async Task RemoveUserAsync(UserAccount? user)
    {
        var target = user ?? SelectedUser;
        if (target is null)
        {
            return;
        }

        var otherActiveAdministrators = Users.Count(account =>
            account.Id != target.Id && account.IsActive && account.Role == "Administrator");
        if (target.IsActive && target.Role == "Administrator" && otherActiveAdministrators == 0)
        {
            Message = "The last active administrator account cannot be removed.";
            return;
        }

        if (!_dialogs.Confirm(
                $"Remove the account '{target.Username}'? This cannot be undone.",
                "Remove user"))
        {
            return;
        }

        IsBusy = true;

        try
        {
            await _services.Users.DeleteAsync(target.Id).ConfigureAwait(true);
            await LoadAsync().ConfigureAwait(true);
            Message = $"Account '{target.Username}' removed.";
        }
        catch (Exception exception)
        {
            Log.Error(exception, "User account could not be removed.");
            SetError("User account could not be removed: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void StartNewAccount()
    {
        IsCreating = true;
        EditorUsername = string.Empty;
        EditorRole = "Operator";
        EditorIsActive = true;
        EditorPassword = string.Empty;
        Message = string.Empty;
    }

    private bool WouldRemoveLastAdministrator(UserAccount? editing, string newRole, bool newActive)
    {
        var remaining = Users.Count(account =>
            account.Id != editing?.Id && account.IsActive && account.Role == "Administrator");
        var remainsAdministrator = newActive && newRole == "Administrator";
        return !remainsAdministrator && remaining == 0;
    }
}
