namespace Forum.Common.Domain;

/// <summary>An object with an identity: two entities are the same when their ids are.</summary>
public abstract class Entity<TId> where TId : notnull
{
    public TId Id { get; protected set; } = default!;

    public override bool Equals(object? obj) => obj is Entity<TId> other && other.GetType() == GetType() && Id.Equals(other.Id);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}

/// <summary>Marks the entity a repository loads and saves as a whole.</summary>
public interface IAggregateRoot;
