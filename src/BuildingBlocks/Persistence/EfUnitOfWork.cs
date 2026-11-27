using Forum.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Forum.Persistence;

/// <summary>The unit of work on an EF Core context: one <c>SaveChanges</c>, and a transaction when asked.</summary>
public sealed class EfUnitOfWork<TDbContext>(TDbContext db) : IUnitOfWork where TDbContext : DbContext
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUniqueViolation(exception, out var constraint))
        {
            // The rows that were refused must not be tried again by a later save on this context.
            db.ChangeTracker.Clear();
            throw new UniqueConstraintException(constraint, exception);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsForeignKeyViolation(exception, out var constraint))
        {
            db.ChangeTracker.Clear();
            throw new ForeignKeyException(constraint, exception);
        }
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        new Transaction(await db.Database.BeginTransactionAsync(cancellationToken));

    private sealed class Transaction(IDbContextTransaction transaction) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}

public static class PostgresErrors
{
    /// <summary>Whether a failed save was a unique index refusing a row, and which index.</summary>
    public static bool IsUniqueViolation(DbUpdateException exception, out string? constraintName)
    {
        var postgres = exception.InnerException as PostgresException;
        constraintName = postgres?.ConstraintName;
        return postgres?.SqlState == PostgresErrorCodes.UniqueViolation;
    }

    /// <summary>Whether a failed save was a foreign key refusing a row, and which key.</summary>
    public static bool IsForeignKeyViolation(DbUpdateException exception, out string? constraintName)
    {
        var postgres = exception.InnerException as PostgresException;
        constraintName = postgres?.ConstraintName;
        return postgres?.SqlState == PostgresErrorCodes.ForeignKeyViolation;
    }
}
