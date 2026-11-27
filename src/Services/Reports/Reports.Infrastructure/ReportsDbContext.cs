using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Reports.Domain;

namespace Reports.Infrastructure;

/// <summary>reports-db as an EF Core context: the only database reports-service touches (C-01).</summary>
public sealed class ReportsDbContext(DbContextOptions<ReportsDbContext> options) : DbContext(options)
{
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<ReportSaga> Sagas => Set<ReportSaga>();
    public DbSet<ReportedUser> ReportedUsers => Set<ReportedUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReportsDbContext).Assembly);
        modelBuilder.AddEventBusTables(); // the outbox and the inbox live in the service's own database
    }
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the service or reaching a database.</summary>
public sealed class ReportsDbContextDesignFactory : IDesignTimeDbContextFactory<ReportsDbContext>
{
    public ReportsDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<ReportsDbContext>)new DbContextOptionsBuilder<ReportsDbContext>()
            .UseForumPostgres("Host=localhost;Database=reports-design-time").Options);
}
