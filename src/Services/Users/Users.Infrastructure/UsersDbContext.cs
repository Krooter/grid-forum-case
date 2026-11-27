using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Users.Domain;

namespace Users.Infrastructure;

/// <summary>users-db as an EF Core context: the only database users-service touches (C-01).</summary>
public sealed class UsersDbContext(DbContextOptions<UsersDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UsersDbContext).Assembly);
        modelBuilder.AddEventBusTables(); // the outbox and the inbox live in the service's own database
    }
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the service or reaching a database.</summary>
public sealed class UsersDbContextDesignFactory : IDesignTimeDbContextFactory<UsersDbContext>
{
    public UsersDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<UsersDbContext>)new DbContextOptionsBuilder<UsersDbContext>()
            .UseForumPostgres("Host=localhost;Database=users-design-time").Options);
}
