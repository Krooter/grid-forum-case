using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;
using Forum.EventBus;
using Forum.Testing;
using Microsoft.EntityFrameworkCore;
using Users.Domain;
using Users.Infrastructure;

namespace Users.Tests;

[CollectionDefinition(Name)]
public sealed class UsersCollection : ICollectionFixture<UsersApp>
{
    public const string Name = "users-service";
}

/// <summary>An account a test registered: enough to sign in as it or to address it.</summary>
public sealed record TestAccount(Guid Id, string Username, string Password);

/// <summary>
/// users-service on a real PostgreSQL, shared by the test classes, started with a support seed.
/// Every test registers accounts under fresh usernames, so the tests don't see each other's rows.
/// The test plays reports-service by delivering <see cref="BlockUser"/>.
/// </summary>
public sealed class UsersApp : IAsyncLifetime
{
    // Test values only; a real deployment sets these through its environment (C-07).
    public const string SupportUsername = "maria";
    public const string SupportDisplayName = "Maria Ionescu";
    public const string SupportPassword = "seeded-support-password";
    public const string Password = "correct-horse-battery";

    private readonly PostgresFixture _postgres = new();

    public ServiceFactory<Program, UsersDbContext> Service { get; private set; } = null!;

    public string ConnectionString => _postgres.ConnectionString;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        Service = NewService(
            ("Seed:SupportUsername", SupportUsername), ("Seed:SupportPassword", SupportPassword),
            ("Seed:SupportDisplayName", SupportDisplayName));

        // Started here, not by the first request: the migrations and this service's seed run before
        // any test starts another instance on the same database, whichever test runs first.
        Service.CreateClient().Dispose();
    }

    public async Task DisposeAsync()
    {
        await Service.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    /// <summary>Another instance of the service on the same database, with its own settings.</summary>
    public ServiceFactory<Program, UsersDbContext> NewService(params (string Key, string Value)[] settings) => new(_postgres.ConnectionString, settings);

    /// <summary>A valid username nobody has used: 26 characters, lower case.</summary>
    public static string NewUsername(string prefix = "user") => $"{prefix}-{Guid.NewGuid():N}"[..26];

    // ── accounts ─────────────────────────────────────────────────────────────

    public Task<HttpResponseMessage> RegisterAsync(string? username, string? password = Password, string? displayName = null) =>
        Service.Anonymous().PostAsJsonAsync("/users", new { username, password, displayName });

    /// <summary>Registers an account; fails the test when the service refuses it.</summary>
    public async Task<TestAccount> RegisteredAsync(string? username = null, string? displayName = null)
    {
        username ??= NewUsername();
        var response = await RegisterAsync(username, Password, displayName);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return new TestAccount((await JsonAsync(response)).GetProperty("id").GetGuid(), username, Password);
    }

    public Task<HttpResponseMessage> LoginAsync(string? username, string? password, ServiceFactory<Program, UsersDbContext>? service = null) =>
        (service ?? Service).Anonymous().PostAsJsonAsync("/auth/login", new { username, password });

    /// <summary>The access token of a sign-in; fails the test when the service refuses it.</summary>
    public async Task<string> TokenAsync(string username, string password)
    {
        var response = await LoginAsync(username, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await JsonAsync(response)).GetProperty("accessToken").GetString()!;
    }

    /// <summary>A client with a token that users-service itself issued at sign-in.</summary>
    public async Task<HttpClient> SignedInAsync(string username, string password)
    {
        var client = Service.Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(username, password));
        return client;
    }

    public Task<HttpClient> SignedInAsync(TestAccount account) => SignedInAsync(account.Username, account.Password);

    /// <summary>A client with a valid token for the account, without the cost of a sign-in.</summary>
    public HttpClient ClientFor(TestAccount account) => Service.ClientFor(account.Id, account.Username);

    /// <summary>The account as support reads it.</summary>
    public async Task<JsonElement> AccountAsync(Guid id) =>
        await Service.SupportClient().GetFromJsonAsync<JsonElement>($"/users/{id}");

    public async Task<string> StatusAsync(Guid id) => (await AccountAsync(id)).GetProperty("status").GetString()!;

    public async Task<Guid> SeededSupportIdAsync() =>
        (await JsonAsync(await LoginAsync(SupportUsername, SupportPassword))).GetProperty("user").GetProperty("id").GetGuid();

    // ── messages ─────────────────────────────────────────────────────────────

    /// <summary>reports-service's command. Pass the same <paramref name="messageId"/> twice to simulate a redelivery.</summary>
    public Task<bool> BlockAsync(Guid userId, string reason = "5 accepted reports", Guid? reportId = null, Guid? messageId = null)
    {
        reportId ??= Guid.NewGuid();
        return Service.DeliverAsync(new BlockUser(userId, reportId.Value, reason), messageId, correlationId: reportId);
    }

    public async Task<IReadOnlyList<UserBlocked>> BlockedEventsAsync(Guid userId) =>
        (await Service.OutboxAsync<UserBlocked>()).Where(e => e.UserId == userId).ToList();

    public async Task<IReadOnlyList<UserBlockFailed>> BlockFailuresAsync(Guid userId) =>
        (await Service.OutboxAsync<UserBlockFailed>()).Where(e => e.UserId == userId).ToList();

    public async Task<IReadOnlyList<UserUnblocked>> UnblockedEventsAsync(Guid userId) =>
        (await Service.OutboxAsync<UserUnblocked>()).Where(e => e.UserId == userId).ToList();

    /// <summary>The correlation ids of the messages of one type that the service sent about a user, oldest first.</summary>
    public async Task<IReadOnlyList<Guid>> CorrelationIdsAsync<T>(Guid userId) where T : IMessage =>
        (await Service.OutboxRowsAsync<T>())
        .Where(row => JsonDocument.Parse(row.Payload).RootElement.GetProperty("userId").GetGuid() == userId)
        .Select(row => row.CorrelationId)
        .ToList();

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>A look into users-db, for what no response shows: the stored password, the number of rows.</summary>
    public Task<List<Account>> StoredAccountsAsync(Expression<Func<Account, bool>> where) =>
        Service.QueryAsync(db => db.Accounts.AsNoTracking().Where(where).ToListAsync());

    /// <summary>
    /// Every column of the accounts with that username, as text: the row as the database holds it.
    /// Bytes are written as hex, the way PostgreSQL shows a bytea.
    /// </summary>
    public Task<List<string>> StoredRowsAsync(string username) =>
        Service.QueryAsync(async db => (await db.Accounts.AsNoTracking().Where(account => account.Username == username).ToListAsync())
            .Select(account => string.Join('|', db.Entry(account).Properties.Select(property =>
                $"{property.Metadata.GetColumnName()}={(property.CurrentValue is byte[] bytes ? Convert.ToHexString(bytes) : property.CurrentValue)}")))
            .ToList());

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    public static async Task<string> ErrorCodeAsync(HttpResponseMessage response) =>
        (await JsonAsync(response)).GetProperty("code").GetString()!;

    /// <summary>An account in a response has exactly the fields of 01 §3, so nothing about the password.</summary>
    public static void AssertAccountShape(JsonElement account) =>
        Assert.Equal(
            ["id", "username", "displayName", "role", "status", "blockedReason", "blockedAt"],
            account.EnumerateObject().Select(property => property.Name));
}
