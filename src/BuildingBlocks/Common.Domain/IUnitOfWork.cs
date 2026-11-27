namespace Forum.Common.Domain;

/// <summary>
/// What an application service needs from the database besides its repositories: saving what it
/// changed, and a transaction when several steps must commit together. Implemented on EF Core in
/// Forum.Persistence; the application layer never sees EF (D-19).
/// </summary>
public interface IUnitOfWork
{
    /// <exception cref="UniqueConstraintException">A unique index refused a row.</exception>
    /// <exception cref="ForeignKeyException">A foreign key refused a row: the row it points at doesn't exist.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts a transaction; disposing it without <see cref="IUnitOfWorkTransaction.CommitAsync"/> rolls back.</summary>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The database refused a row because a unique index already holds its key. This is how a rule that
/// must hold under concurrency reports "someone got there first" (C-05).
/// </summary>
public sealed class UniqueConstraintException(string? constraintName, Exception inner)
    : Exception($"Unique constraint '{constraintName}' was violated.", inner)
{
    public string? ConstraintName { get; } = constraintName;
}

/// <summary>
/// The database refused a row because the row it points at doesn't exist, or was deleted at the same
/// moment. This is how "the parent is gone" is answered without reading the parent first (C-05).
/// </summary>
public sealed class ForeignKeyException(string? constraintName, Exception inner)
    : Exception($"Foreign key '{constraintName}' was violated.", inner)
{
    public string? ConstraintName { get; } = constraintName;
}
