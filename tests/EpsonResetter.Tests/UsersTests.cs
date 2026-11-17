using EpsonResetter.App.Services;
using EpsonResetter.App.ViewModels;
using EpsonResetter.Core.Settings;
using EpsonResetter.Infrastructure.Persistence;

namespace EpsonResetter.Tests;

[Collection("SqlitePath")]
public sealed class UsersTests : IDisposable
{
    private readonly string _directory;

    public UsersTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "epson-resetter-tests", Guid.NewGuid().ToString("N"));
        SqliteDatabase.CurrentDatabasePath = Path.Combine(_directory, "test.db");
    }

    public void Dispose()
    {
        SqliteDatabase.ResetToDefaultPath();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        if (Directory.Exists(_directory))
        {
            try
            {
                Directory.Delete(_directory, recursive: true);
            }
            catch (IOException)
            {
                // Best effort cleanup.
            }
        }
    }

    private AppServices CreateServices() => new(new AppSettings());

    [Fact]
    public async Task Seeded_Admin_Can_Authenticate()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");

        var account = await services.Users.ValidateCredentialsAsync("admin", "admin123");

        Assert.NotNull(account);
        Assert.Equal("Administrator", account.Role);
        Assert.True(account.IsActive);
    }

    [Fact]
    public async Task Seeding_Is_Idempotent()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");
        await services.Users.EnsureSeededAsync("other", "other123");

        var users = await services.Users.ListAsync();

        Assert.Single(users);
        Assert.Equal("admin", users[0].Username);
    }

    [Fact]
    public async Task Wrong_Password_Is_Rejected()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");

        Assert.Null(await services.Users.ValidateCredentialsAsync("admin", "wrong-password"));
    }

    [Fact]
    public async Task Disabled_Account_Cannot_Authenticate()
    {
        var services = CreateServices();
        var created = await services.Users.CreateAsync("operator1", "secret123", "Operator", isActive: false);

        Assert.Null(await services.Users.ValidateCredentialsAsync("operator1", "secret123"));
        Assert.False(created.IsActive);
    }

    [Fact]
    public async Task Duplicate_Username_Is_Rejected()
    {
        var services = CreateServices();
        await services.Users.CreateAsync("operator1", "secret123", "Operator", isActive: true);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => services.Users.CreateAsync("OPERATOR1", "othersecret", "Operator", isActive: true));
    }

    [Fact]
    public async Task Save_And_Reset_Password_Flow()
    {
        var services = CreateServices();
        var created = await services.Users.CreateAsync("operator1", "secret123", "Operator", isActive: true);

        await services.Users.UpdateAsync(created.Id, "Administrator", isActive: true);
        await services.Users.SetPasswordAsync(created.Id, "newsecret456");

        Assert.Null(await services.Users.ValidateCredentialsAsync("operator1", "secret123"));
        var account = await services.Users.ValidateCredentialsAsync("operator1", "newsecret456");

        Assert.NotNull(account);
        Assert.Equal("Administrator", account.Role);
    }

    [Fact]
    public async Task ViewModel_Creates_And_Loads_Accounts()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");
        var vm = new UsersViewModel(services, new FakeDialogService());

        await vm.ActivateAsync();

        Assert.Contains(vm.Users, account => account.Username == "admin");
    }

    [Fact]
    public async Task ViewModel_Add_Command_Persists_New_Account()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");
        var vm = new UsersViewModel(services, new FakeDialogService());
        await vm.ActivateAsync();

        vm.NewUserCommand.Execute(null);
        vm.EditorUsername = "operator1";
        vm.EditorRole = "Operator";
        vm.EditorPassword = "secret123";

        await vm.SaveCommand.ExecuteAsync(null);

        var account = await services.Users.ValidateCredentialsAsync("operator1", "secret123");
        Assert.NotNull(account);
        Assert.Contains(vm.Users, user => user.Username == "operator1");
    }

    [Fact]
    public async Task ViewModel_Rejects_Duplicate_Username()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");
        var vm = new UsersViewModel(services, new FakeDialogService());
        await vm.ActivateAsync();

        vm.NewUserCommand.Execute(null);
        vm.EditorUsername = "ADMIN";
        vm.EditorPassword = "secret123";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("The username 'ADMIN' is already in use.", vm.Message);
    }

    [Fact]
    public async Task ViewModel_Cannot_Remove_Last_Administrator()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");
        var vm = new UsersViewModel(services, new FakeDialogService { ConfirmResult = true });
        await vm.ActivateAsync();

        var admin = vm.Users.Single(account => account.Username == "admin");
        await vm.RemoveUserCommand.ExecuteAsync(admin);

        Assert.Contains(vm.Users, account => account.Username == "admin");
        Assert.Single(await services.Users.ListAsync());
    }

    [Fact]
    public async Task ViewModel_Cannot_Demote_Last_Administrator()
    {
        var services = CreateServices();
        await services.Users.EnsureSeededAsync("admin", "admin123");
        var vm = new UsersViewModel(services, new FakeDialogService());
        await vm.ActivateAsync();

        vm.SelectedUser = vm.Users.Single(account => account.Username == "admin");
        vm.EditorRole = "Operator";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("At least one active administrator account is required.", vm.Message);
        var account = await services.Users.ValidateCredentialsAsync("admin", "admin123");
        Assert.Equal("Administrator", account?.Role);
    }
}
