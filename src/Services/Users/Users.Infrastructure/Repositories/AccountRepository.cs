using Forum.Persistence;
using Microsoft.EntityFrameworkCore;
using Users.Application;
using Users.Domain;

namespace Users.Infrastructure.Repositories;

public sealed class AccountRepository(UsersDbContext db) : IAccountRepository
{
    public Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Accounts.AsNoTracking().SingleOrDefaultAsync(account => account.Id == id, cancellationToken);

    public Task<Account?> FindByUsernameAsync(string username, CancellationToken cancellationToken) =>
        db.Accounts.AsNoTracking().SingleOrDefaultAsync(account => account.Username == username, cancellationToken);

    /// <summary>The "C" collation orders by code point, which keeps the order the same on every machine.</summary>
    public async Task<IReadOnlyList<Account>> ListAsync(CancellationToken cancellationToken) =>
        await db.Accounts.AsNoTracking().OrderBy(account => EF.Functions.Collate(account.Username, "C")).ToListAsync(cancellationToken);

    public void Add(Account account) => db.Accounts.Add(account);

    public async Task<Account?> LockAsync(Guid id, DateTime now, CancellationToken cancellationToken)
    {
        // The lock first, then the read: the account is loaded with its row held (D-22).
        var row = db.Accounts.Where(account => account.Id == id);
        if (!await row.LockAsync(account => account.UpdatedAt, now, cancellationToken)) return null;

        return await row.SingleAsync(cancellationToken);
    }
}
