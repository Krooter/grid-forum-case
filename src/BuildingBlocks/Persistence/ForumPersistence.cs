using Forum.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Forum.Persistence;

public static class ForumPersistence
{
    /// <summary>
    /// The service's own database, <c>ConnectionStrings:Db</c>, as an EF Core context (D-18): the
    /// scoped context a request or a message works with, a factory for the rare second context,
    /// the unit of work on top of it, and the migrations applied at startup (D-20).
    /// Call it before anything that adds a hosted service, so the tables exist when those start.
    /// </summary>
    public static IServiceCollection AddForumPersistence<TDbContext>(this IServiceCollection services, IConfiguration configuration)
        where TDbContext : DbContext
    {
        var connectionString = configuration.GetConnectionString("Db")
            ?? throw new InvalidOperationException("ConnectionStrings:Db isn't configured");

        // The factory registration also registers the context itself as scoped.
        services.AddDbContextFactory<TDbContext>(options => options.UseForumPostgres(connectionString));
        services.AddScoped<IUnitOfWork, EfUnitOfWork<TDbContext>>();
        services.AddHostedService<MigrationRunner<TDbContext>>();
        services.AddSingleton<TimeProvider>(new StoredTimeProvider());
        return services;
    }

    /// <summary>The options every context shares; also used by the design-time factories that create migrations.</summary>
    public static DbContextOptionsBuilder UseForumPostgres(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();
}

/// <summary>Applies the service's EF Core migrations before the service does anything else (D-20).</summary>
public sealed class MigrationRunner<TDbContext>(IDbContextFactory<TDbContext> contexts, ILogger<MigrationRunner<TDbContext>> logger)
    : IHostedService where TDbContext : DbContext
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        await db.Database.MigrateAsync(cancellationToken);
        if (pending.Count > 0) logger.LogInformation("Applied migrations: {Migrations}", string.Join(", ", pending));
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// The clock the services use: the system's, cut to the microsecond. PostgreSQL keeps timestamps to
/// the microsecond and .NET's are finer, so without this a time in a response or a message would
/// differ from the same time read back from the database.
/// </summary>
public sealed class StoredTimeProvider : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        var now = base.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
