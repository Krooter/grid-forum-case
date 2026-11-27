using Forum.Common.Domain;
using Forum.Contracts;
using Forum.EventBus;
using Users.Domain;

namespace Users.Application;

/// <summary>The use cases behind the HTTP API of spec/features/01-accounts.md §2 and §3, and the support seed of §1.</summary>
public sealed class AccountService(
    IAccountRepository accounts,
    IPasswordHasher passwords,
    IUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock)
{
    private DateTime Now => clock.UtcNowAsStored();

    public async Task<RegisterResult> RegisterAsync(string? username, string? password, string? displayName, CancellationToken cancellationToken)
    {
        var name = AccountRules.NormaliseUsername(username);
        if (!AccountRules.IsValidUsername(name)) return new RegisterResult.InvalidUsername();
        if (!AccountRules.IsValidPassword(password)) return new RegisterResult.InvalidPassword();

        // A missing or blank display name becomes the username; one that is given keeps the rule of PUT.
        var shown = AccountRules.NormaliseDisplayName(displayName) is { Length: > 0 } given ? given : name;
        if (!AccountRules.IsValidDisplayName(shown)) return new RegisterResult.InvalidDisplayName();

        return await AddAsync(Account.Register(name, shown, passwords.Hash(password!), Now), cancellationToken) is { } account
            ? new RegisterResult.Registered(account)
            : new RegisterResult.UsernameTaken();
    }

    /// <summary>
    /// Creates a support account, for the seed at startup (01 §1). It is an account like any other,
    /// so the rules of the username and the password apply; a taken username is left as it is.
    /// </summary>
    public async Task<CreateSupportResult> CreateSupportAccountAsync(string username, string password, string? displayName, CancellationToken cancellationToken)
    {
        var name = AccountRules.NormaliseUsername(username);
        if (!AccountRules.IsValidUsername(name)) return CreateSupportResult.InvalidUsername;
        if (!AccountRules.IsValidPassword(password)) return CreateSupportResult.InvalidPassword;
        // Like registering: a missing or blank display name means the username is shown (01 §1).
        var shown = AccountRules.NormaliseDisplayName(displayName) is { Length: > 0 } given ? given : name;
        if (!AccountRules.IsValidDisplayName(shown)) return CreateSupportResult.InvalidDisplayName;

        return await AddAsync(Account.Support(name, shown, passwords.Hash(password), Now), cancellationToken) is null
            ? CreateSupportResult.UsernameTaken
            : CreateSupportResult.Created;
    }

    /// <summary>
    /// Saves a new account; <c>null</c> when the username is taken. No "is the name free?" query
    /// first: the unique index answers, also for two requests at the same moment (01 §3, C-05).
    /// </summary>
    private async Task<AccountDto?> AddAsync(Account account, CancellationToken cancellationToken)
    {
        accounts.Add(account);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintException)
        {
            return null;
        }

        return AccountDto.From(account);
    }

    public async Task<LoginResult> SignInAsync(string? username, string? password, CancellationToken cancellationToken)
    {
        var account = await accounts.FindByUsernameAsync(AccountRules.NormaliseUsername(username), cancellationToken);

        // One answer for an unknown username and a wrong password, after the same work.
        if (!passwords.Verify(password ?? "", account?.Password) || account is null) return new LoginResult.InvalidCredentials();

        // After the password: only someone who knows it learns that the account is blocked (01 §2).
        if (account.IsBlocked) return new LoginResult.AccountBlocked();

        return new LoginResult.SignedIn(AccountDto.From(account));
    }

    public async Task<IReadOnlyList<AccountDto>> ListAsync(CancellationToken cancellationToken) =>
        (await accounts.ListAsync(cancellationToken)).Select(AccountDto.From).ToList();

    public async Task<AccountDto?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await accounts.FindAsync(id, cancellationToken) is { } account ? AccountDto.From(account) : null;

    /// <summary>
    /// Changes a display name, checked in the order of 01 §3. The caller's row is locked while its
    /// status is read, so a block that lands at the same moment comes either before the change,
    /// which is then refused, or after it (01 §4).
    /// </summary>
    public async Task<RenameResult> RenameAsync(Guid callerId, bool callerIsSupport, Guid id, string? displayName, CancellationToken cancellationToken)
    {
        if (id != callerId && !callerIsSupport) return new RenameResult.NotAllowed();

        var shown = AccountRules.NormaliseDisplayName(displayName);
        if (!AccountRules.IsValidDisplayName(shown)) return new RenameResult.InvalidDisplayName();

        var now = Now;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        // A support token doesn't have to belong to a row here; no row means not blocked.
        var caller = await accounts.LockAsync(callerId, now, cancellationToken);
        if (caller is { IsBlocked: true }) return new RenameResult.CallerBlocked();

        var account = id == callerId ? caller : await accounts.LockAsync(id, now, cancellationToken);
        if (account is null) return new RenameResult.NotFound();

        account.Rename(shown, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RenameResult.Renamed(AccountDto.From(account));
    }

    /// <summary>Lifts a block. The status change and UserUnblocked are saved in one transaction (01 §5, C-03).</summary>
    public async Task<UnblockResult> UnblockAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = Now;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        // Locked before deciding: of two unblocks at the same moment, one finds the account active.
        var account = await accounts.LockAsync(id, now, cancellationToken);
        if (account is null) return new UnblockResult.NotFound();
        if (!account.Unblock(now)) return new UnblockResult.NotBlocked();

        // 11 §1: the correlation id of UserUnblocked is the user.
        eventBus.Publish(new UserUnblocked(account.Id, now.AsMoment()), correlationId: account.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new UnblockResult.Unblocked(AccountDto.From(account));
    }
}
