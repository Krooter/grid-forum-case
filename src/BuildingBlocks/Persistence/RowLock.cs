using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Forum.Persistence;

public static class RowLock
{
    /// <summary>
    /// Locks the matching rows until the end of the current transaction, by updating them (D-22).
    /// EF Core has no <c>SELECT … FOR UPDATE</c>; an <c>UPDATE</c> takes the same row lock, and a
    /// second transaction that tries to lock the row waits here until the first one ends. Load the
    /// entity after this call, so it is read with the lock held.
    /// </summary>
    /// <param name="touched">The row's "last changed" column, which the lock sets.</param>
    /// <returns><c>false</c> when no row matches.</returns>
    public static async Task<bool> LockAsync<TEntity>(
        this IQueryable<TEntity> rows, Expression<Func<TEntity, DateTime>> touched, DateTime now, CancellationToken cancellationToken)
        where TEntity : class =>
        await rows.ExecuteUpdateAsync(setters => setters.SetProperty(touched, now), cancellationToken) > 0;
}
