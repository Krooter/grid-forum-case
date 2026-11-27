using Users.Domain;

namespace Users.Application;

/// <summary>
/// An account as a response shows it (spec/features/01-accounts.md §3). The stored password isn't
/// here, so it can't end up in a response by accident.
/// </summary>
public sealed record AccountDto(
    Guid Id, string Username, string DisplayName, string Role, AccountStatus Status, string? BlockedReason, DateTime? BlockedAt)
{
    public static AccountDto From(Account account) => new(
        account.Id, account.Username, account.DisplayName, account.Role, account.Status, account.BlockedReason, account.BlockedAt);
}

public abstract record RegisterResult
{
    public sealed record Registered(AccountDto Account) : RegisterResult;
    public sealed record InvalidUsername : RegisterResult;
    public sealed record InvalidPassword : RegisterResult;
    public sealed record InvalidDisplayName : RegisterResult;
    public sealed record UsernameTaken : RegisterResult;
}

public abstract record LoginResult
{
    /// <summary>The password is right and the account is active; the API layer issues the token for it.</summary>
    public sealed record SignedIn(AccountDto Account) : LoginResult;
    public sealed record InvalidCredentials : LoginResult;
    public sealed record AccountBlocked : LoginResult;
}

public abstract record RenameResult
{
    public sealed record Renamed(AccountDto Account) : RenameResult;
    public sealed record NotAllowed : RenameResult;
    public sealed record InvalidDisplayName : RenameResult;
    public sealed record CallerBlocked : RenameResult;
    public sealed record NotFound : RenameResult;
}

public abstract record UnblockResult
{
    public sealed record Unblocked(AccountDto Account) : UnblockResult;
    public sealed record NotBlocked : UnblockResult;
    public sealed record NotFound : UnblockResult;
}

public enum CreateSupportResult { Created, UsernameTaken, InvalidUsername, InvalidPassword, InvalidDisplayName }
