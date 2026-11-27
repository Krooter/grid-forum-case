using Users.Domain;

namespace Users.Application;

/// <summary>What the use cases need from storage for accounts. Implemented on EF Core in Users.Infrastructure.</summary>
public interface IAccountRepository
{
    Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The account with that username, as stored (lower case); <c>null</c> when there is none.</summary>
    Task<Account?> FindByUsernameAsync(string username, CancellationToken cancellationToken);

    /// <summary>Every account, by username, in the same order on every machine.</summary>
    Task<IReadOnlyList<Account>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds an account to the next save. Whether the username is free isn't asked here: the unique
    /// index answers at the save, as a <see cref="Forum.Common.Domain.UniqueConstraintException"/> (C-05).
    /// </summary>
    void Add(Account account);

    /// <summary>
    /// Locks the account's row for the rest of the transaction and loads it, so everything that
    /// reads its status to decide runs one after the other (D-22). <c>null</c> when there is no
    /// such account. Call it inside a transaction.
    /// </summary>
    Task<Account?> LockAsync(Guid id, DateTime now, CancellationToken cancellationToken);
}

/// <summary>
/// Turns a password into what is stored, and checks one against it (spec/features/01-accounts.md §1).
/// The algorithm and its parameters are infrastructure.
/// </summary>
public interface IPasswordHasher
{
    StoredPassword Hash(string password);

    /// <summary>With no stored password it still does the work of a check and answers <c>false</c>.</summary>
    bool Verify(string password, StoredPassword? stored);
}
