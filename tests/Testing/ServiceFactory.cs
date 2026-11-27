using System.Net.Http.Headers;
using Forum.EventBus;
using Forum.EventBus.RabbitMq;
using Forum.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Forum.Testing;

/// <summary>
/// One service, in memory, on the test database, with the broker switched off. A test plays the
/// other services itself: <see cref="DeliverAsync"/> hands the service a message through the same
/// dispatcher its queue consumer uses, and <see cref="OutboxAsync{T}"/> reads what it sent.
/// </summary>
public sealed class ServiceFactory<TProgram, TDbContext>(string connectionString, params (string Key, string Value)[] settings)
    : WebApplicationFactory<TProgram> where TProgram : class where TDbContext : DbContext
{
    public const string JwtSecret = "test-only-secret-test-only-secret-0123456789";

    private static readonly IConfiguration TokenConfiguration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Secret"] = JwtSecret })
        .Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Db", connectionString);
        builder.UseSetting("Jwt:Secret", JwtSecret);
        builder.UseSetting("Messaging:Enabled", "false");
        foreach (var (key, value) in settings) builder.UseSetting(key, value);
    }

    /// <summary>A client without a token.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A client logged in as the given account.</summary>
    public HttpClient ClientFor(Guid userId, string username = "user", string role = ForumAuth.UserRole)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", ForumAuth.IssueToken(TokenConfiguration, userId, username, role, TimeSpan.FromMinutes(5)));
        return client;
    }

    public HttpClient SupportClient() => ClientFor(Guid.NewGuid(), "support", ForumAuth.SupportRole);

    /// <summary>Delivers a message as the broker would. Pass the same <paramref name="messageId"/> twice to simulate a redelivery.</summary>
    /// <returns><c>false</c> when the service skipped it as already handled.</returns>
    public Task<bool> DeliverAsync(IMessage message, Guid? messageId = null, Guid? correlationId = null) =>
        Services.GetRequiredService<IMessageDispatcher>().DispatchAsync(new MessageEnvelope(
            messageId ?? Guid.NewGuid(), message.GetType().Name, correlationId ?? Guid.NewGuid(), DateTimeOffset.UtcNow, MessageJson.Serialize(message)));

    /// <summary>The messages of one type that the service has put in its outbox, oldest first.</summary>
    public async Task<IReadOnlyList<T>> OutboxAsync<T>() where T : IMessage =>
        (await OutboxRowsAsync<T>()).Select(row => (T)MessageJson.Deserialize(row.Payload, typeof(T))).ToList();

    /// <summary>The outbox rows of one type, with their message and correlation ids.</summary>
    public Task<List<OutboxMessage>> OutboxRowsAsync<T>() where T : IMessage =>
        QueryAsync(db => db.Set<OutboxMessage>().AsNoTracking().Where(row => row.Type == typeof(T).Name).OrderBy(row => row.Seq).ToListAsync());

    /// <summary>Runs a query, or arranges data, on the service's own context in a scope of its own.</summary>
    public async Task<TResult> QueryAsync<TResult>(Func<TDbContext, Task<TResult>> query)
    {
        await using var scope = Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TDbContext>());
    }
}
