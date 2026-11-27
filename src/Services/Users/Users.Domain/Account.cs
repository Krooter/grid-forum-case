using Forum.Common.Domain;

namespace Users.Domain;

public enum AccountStatus { Active, Blocked }

/// <summary>What <see cref="Account.Block"/> did (spec/features/01-accounts.md §5).</summary>
public enum BlockOutcome { Blocked, AlreadyBlocked, ProtectedAccount }

/// <summary>
/// A password as it is stored: the hash, its salt and the work that made it, never the password
/// itself. The domain carries it and doesn't look inside; hashing is infrastructure.
/// </summary>
public sealed record StoredPassword(byte[] Hash, byte[] Salt, int Iterations);

/// <summary>
/// An account (spec/features/01-accounts.md §1): who it is, its role, and whether it is blocked.
/// The entity keeps its own rules: what a valid name is, that support staff can't be blocked, and
/// that a blocked account has a reason and a time while an active one has neither.
/// </summary>
public sealed class Account : Entity<Guid>, IAggregateRoot
{
    public const string UserRole = "user";
    public const string SupportRole = "support";

    private Account() { } // EF Core

    public string Username { get; private set; } = "";
    public string DisplayName { get; private set; } = "";
    public byte[] PasswordHash { get; private set; } = [];
    public byte[] PasswordSalt { get; private set; } = [];
    public int PasswordIterations { get; private set; }
    public string Role { get; private set; } = UserRole;
    public AccountStatus Status { get; private set; }
    public string? BlockedReason { get; private set; }
    public DateTime? BlockedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>Registering creates a <c>user</c>.</summary>
    public static Account Register(string username, string displayName, StoredPassword password, DateTime now) =>
        Create(username, displayName, password, UserRole, now);

    /// <summary>The support account of the seed (spec/features/01-accounts.md §1).</summary>
    public static Account Support(string username, string displayName, StoredPassword password, DateTime now) =>
        Create(username, displayName, password, SupportRole, now);

    private static Account Create(string username, string displayName, StoredPassword password, string role, DateTime now)
    {
        if (!AccountRules.IsValidUsername(username))
            throw new ArgumentException("A username is 3 to 32 characters from a-z, 0-9, _ and -.", nameof(username));
        if (!AccountRules.IsValidDisplayName(displayName))
            throw new ArgumentException("A display name is 1 to 64 characters.", nameof(displayName));
        if (password.Iterations <= 0)
            throw new ArgumentException("A stored password records the work that made it.", nameof(password));

        return new Account
        {
            Id = Guid.CreateVersion7(), Username = username, DisplayName = displayName,
            PasswordHash = password.Hash, PasswordSalt = password.Salt, PasswordIterations = password.Iterations,
            Role = role, Status = AccountStatus.Active, CreatedAt = now, UpdatedAt = now,
        };
    }

    public StoredPassword Password => new(PasswordHash, PasswordSalt, PasswordIterations);

    public bool IsSupport => Role == SupportRole;

    public bool IsBlocked => Status == AccountStatus.Blocked;

    /// <summary>
    /// Applies a block (01 §5). Support staff can't be blocked by reports. A second block of a
    /// blocked account changes nothing: the reason and the time of the first one stay.
    /// </summary>
    public BlockOutcome Block(string reason, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (IsSupport) return BlockOutcome.ProtectedAccount;
        if (IsBlocked) return BlockOutcome.AlreadyBlocked;

        Status = AccountStatus.Blocked;
        BlockedReason = reason;
        BlockedAt = now;
        UpdatedAt = now;
        return BlockOutcome.Blocked;
    }

    /// <summary>Lifts a block: active again, without the reason and the time.</summary>
    /// <returns><c>false</c> when the account isn't blocked; nothing changes.</returns>
    public bool Unblock(DateTime now)
    {
        if (!IsBlocked) return false;

        Status = AccountStatus.Active;
        BlockedReason = null;
        BlockedAt = null;
        UpdatedAt = now;
        return true;
    }

    /// <summary>Changes the display name; the username never changes.</summary>
    public void Rename(string displayName, DateTime now)
    {
        if (!AccountRules.IsValidDisplayName(displayName))
            throw new ArgumentException("A display name is 1 to 64 characters.", nameof(displayName));

        DisplayName = displayName;
        UpdatedAt = now;
    }
}
