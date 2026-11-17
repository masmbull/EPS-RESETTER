namespace EpsonResetter.Core.Models;

/// <summary>A local administrator or operator account. The password is only ever stored as a salted hash.</summary>
public sealed class UserAccount
{
    public long Id { get; set; }

    public string Username { get; set; } = string.Empty;

    public string Role { get; set; } = "Operator";

    public bool IsActive { get; set; } = true;

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
