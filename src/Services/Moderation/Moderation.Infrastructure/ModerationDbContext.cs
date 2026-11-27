using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Moderation.Domain;

namespace Moderation.Infrastructure;

/// <summary>moderation-db as an EF Core context: the only database moderation-service touches (C-01).</summary>
public sealed class ModerationDbContext(DbContextOptions<ModerationDbContext> options) : DbContext(options)
{
    public DbSet<Rule> Rules => Set<Rule>();
    public DbSet<Assessment> Assessments => Set<Assessment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ModerationDbContext).Assembly);
        modelBuilder.AddEventBusTables(); // the outbox and the inbox live in the service's own database
    }
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the service or reaching a database.</summary>
public sealed class ModerationDbContextDesignFactory : IDesignTimeDbContextFactory<ModerationDbContext>
{
    public ModerationDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<ModerationDbContext>)new DbContextOptionsBuilder<ModerationDbContext>()
            .UseForumPostgres("Host=localhost;Database=moderation-design-time").Options);
}
