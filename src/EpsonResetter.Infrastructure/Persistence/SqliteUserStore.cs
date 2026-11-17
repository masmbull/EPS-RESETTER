using EpsonResetter.Core.Models;
using EpsonResetter.Core.Services;
using Microsoft.Data.Sqlite;

namespace EpsonResetter.Infrastructure.Persistence;

public sealed class SqliteUserStore : IUserStore
{
    public async Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT id, username, role, is_active, created_at_utc
            FROM users
            ORDER BY username COLLATE NOCASE;
            """;

        var accounts = new List<UserAccount>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            accounts.Add(ReadAccount(reader));
        }

        return accounts;
    }

    public async Task<UserAccount> CreateAsync(string username, string password, string role, bool isActive, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentException.ThrowIfNullOrWhiteSpace(role);

        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO users (username, password_hash, role, is_active, created_at_utc)
            VALUES ($username, $hash, $role, $active, $created);
            """;

        command.Parameters.AddWithValue("$username", username.Trim());
        command.Parameters.AddWithValue("$hash", PasswordHasher.Hash(password));
        command.Parameters.AddWithValue("$role", role);
        command.Parameters.AddWithValue("$active", isActive ? 1 : 0);
        command.Parameters.AddWithValue("$created", SqliteActivityStore.ToStoredTime(DateTime.UtcNow));

        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException($"The username '{username.Trim()}' is already in use.", exception);
        }

        command.CommandText = "SELECT last_insert_rowid();";
        command.Parameters.Clear();
        var id = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));

        return new UserAccount
        {
            Id = id,
            Username = username.Trim(),
            Role = role,
            IsActive = isActive,
            CreatedUtc = DateTime.UtcNow
        };
    }

    public async Task UpdateAsync(long id, string role, bool isActive, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);

        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE users SET role = $role, is_active = $active WHERE id = $id;";
        command.Parameters.AddWithValue("$role", role);
        command.Parameters.AddWithValue("$active", isActive ? 1 : 0);
        command.Parameters.AddWithValue("$id", id);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SetPasswordAsync(long id, string newPassword, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPassword);

        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE users SET password_hash = $hash WHERE id = $id;";
        command.Parameters.AddWithValue("$hash", PasswordHasher.Hash(newPassword));
        command.Parameters.AddWithValue("$id", id);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = "DELETE FROM users WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
    }

    public async Task<UserAccount?> ValidateCredentialsAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT id, username, role, is_active, created_at_utc, password_hash
            FROM users
            WHERE username = $username;
            """;

        command.Parameters.AddWithValue("$username", username.Trim());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            // Run a dummy verification so the timing does not reveal whether the account exists.
            _ = PasswordHasher.Verify(password, "pbkdf2-sha256$100000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=");
            return null;
        }

        var account = ReadAccount(reader);
        var storedHash = reader.GetString(5);

        if (!account.IsActive || !PasswordHasher.Verify(password, storedHash))
        {
            return null;
        }

        return account;
    }

    public async Task EnsureSeededAsync(string defaultUsername, string defaultPassword, CancellationToken cancellationToken = default)
    {
        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM users;";
        var count = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
        if (count > 0)
        {
            return;
        }

        var username = string.IsNullOrWhiteSpace(defaultUsername) ? "admin" : defaultUsername.Trim();
        var password = string.IsNullOrWhiteSpace(defaultPassword) ? "admin123" : defaultPassword;

        await CreateAsync(username, password, "Administrator", isActive: true, cancellationToken).ConfigureAwait(false);
    }

    private static UserAccount ReadAccount(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt64(0),
        Username = reader.GetString(1),
        Role = reader.GetString(2),
        IsActive = reader.GetInt32(3) == 1,
        CreatedUtc = SqliteActivityStore.FromStoredTime(reader.GetString(4))
    };
}
