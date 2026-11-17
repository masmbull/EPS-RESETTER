using EpsonResetter.Core.Models;

namespace EpsonResetter.Core.Services;

public interface IUserStore
{
    Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a new account. Throws <see cref="InvalidOperationException"/> when the username is already taken.</summary>
    Task<UserAccount> CreateAsync(string username, string password, string role, bool isActive, CancellationToken cancellationToken = default);

    Task UpdateAsync(long id, string role, bool isActive, CancellationToken cancellationToken = default);

    Task SetPasswordAsync(long id, string newPassword, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Returns the matching active account, or null when the credentials are invalid or the account is disabled.</summary>
    Task<UserAccount?> ValidateCredentialsAsync(string username, string password, CancellationToken cancellationToken = default);

    /// <summary>Inserts a default administrator account when the users table is empty.</summary>
    Task EnsureSeededAsync(string defaultUsername, string defaultPassword, CancellationToken cancellationToken = default);
}
