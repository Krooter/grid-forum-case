using Forum.EventBus.RabbitMq;
using Forum.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Posts.Domain;

namespace Posts.Infrastructure;

/// <summary>posts-db as an EF Core context: the only database posts-service touches (C-01).</summary>
public sealed class PostsDbContext(DbContextOptions<PostsDbContext> options) : DbContext(options)
{
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Reply> Replies => Set<Reply>();
    public DbSet<BlockedAuthor> BlockedAuthors => Set<BlockedAuthor>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PostsDbContext).Assembly);
        modelBuilder.AddEventBusTables(); // the outbox and the inbox live in the service's own database
    }
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the service or reaching a database.</summary>
public sealed class PostsDbContextDesignFactory : IDesignTimeDbContextFactory<PostsDbContext>
{
    public PostsDbContext CreateDbContext(string[] args) =>
        new((DbContextOptions<PostsDbContext>)new DbContextOptionsBuilder<PostsDbContext>()
            .UseForumPostgres("Host=localhost;Database=posts-design-time").Options);
}
