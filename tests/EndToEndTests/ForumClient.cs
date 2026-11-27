using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace EndToEndTests;

/// <summary>Runs a test only when <c>FORUM_E2E=1</c>: these tests need the Compose stack running (D-13).</summary>
public sealed class E2EFactAttribute : FactAttribute
{
    public E2EFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("FORUM_E2E") != "1")
            Skip = "End-to-end tests run with FORUM_E2E=1 against `docker compose up`.";
    }
}

public sealed record Account(Guid Id, string Username, string Token);

/// <summary>
/// The forum as a client sees it: one address, the API gateway, and nothing else. Every helper that
/// depends on the saga waits for the outcome, because a report is decided after it is answered.
/// </summary>
public static class ForumClient
{
    private const string Password = "e2e-password-123";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // Everything goes through the API gateway (D-21); the four names say which service answers.
    private static readonly string Gateway = Environment.GetEnvironmentVariable("FORUM_GATEWAY_URL") ?? "http://localhost:5100";

    public static readonly HttpClient Users = new() { BaseAddress = new Uri(Gateway) };
    public static readonly HttpClient Posts = new() { BaseAddress = new Uri(Gateway) };
    public static readonly HttpClient Reports = new() { BaseAddress = new Uri(Gateway) };
    public static readonly HttpClient Moderation = new() { BaseAddress = new Uri(Gateway) };

    public const string SpamTitle = "Limited offer";
    public const string SpamContent = "Buy now!!! Free money, click here: example.test/win";
    public const string HarmlessTitle = "Tempo";
    public const string HarmlessContent = "I think the second movement is played too fast in this recording.";

    // ── accounts ─────────────────────────────────────────────────────────────

    /// <summary>Registers a new account with a unique name and signs it in.</summary>
    public static async Task<Account> RegisterAsync(string prefix)
    {
        var username = $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(32, prefix.Length + 13)];
        var created = await Users.PostAsJsonAsync("/users", new { username, password = Password });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await SignInAsync(username, Password);
    }

    public static async Task<Account> SignInAsync(string username, string password)
    {
        var response = await LoginAsync(username, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return new Account(body.GetProperty("user").GetProperty("id").GetGuid(), username, body.GetProperty("accessToken").GetString()!);
    }

    public static Task<HttpResponseMessage> LoginAsync(string username, string password = Password) =>
        Users.PostAsJsonAsync("/auth/login", new { username, password });

    public static Task<Account> SupportAsync() => SignInAsync(
        Environment.GetEnvironmentVariable("FORUM_SUPPORT_USERNAME") ?? "maria",
        Environment.GetEnvironmentVariable("FORUM_SUPPORT_PASSWORD") ?? "support-local-only");

    // ── calls ────────────────────────────────────────────────────────────────

    public static async Task<HttpResponseMessage> SendAsync(HttpClient service, HttpMethod method, string path, Account? account = null, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (account is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await service.SendAsync(request);
    }

    public static async Task<JsonElement> GetAsync(HttpClient service, string path, Account? account = null)
    {
        var response = await SendAsync(service, HttpMethod.Get, path, account);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static async Task<string> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    public static async Task<Guid> PostAsync(Account author, string title, string content)
    {
        var response = await SendAsync(Posts, HttpMethod.Post, "/posts", author, new { title, content });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    /// <summary>A reply to a post (spec/features/02-posts.md §2).</summary>
    public static async Task<Guid> ReplyAsync(Account author, Guid post, string content)
    {
        var response = await SendAsync(Posts, HttpMethod.Post, $"/posts/{post}/replies", author, new { content });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public static Task<HttpResponseMessage> ReportAsync(Account reporter, Guid reportedUserId, Guid postId, string reason = "This breaks the forum rules") =>
        SendAsync(Reports, HttpMethod.Post, "/reports", reporter, new { reportedUserId, postId, reason });

    /// <summary>Files a report and waits until the saga has decided it.</summary>
    public static async Task<JsonElement> DecidedReportAsync(Account reporter, Guid reportedUserId, Guid postId, string reason = "This breaks the forum rules")
    {
        var response = await ReportAsync(reporter, reportedUserId, postId, reason);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return await EventuallyAsync(
            () => GetAsync(Reports, $"/reports/{id}", reporter),
            report => report.GetProperty("status").GetString() != "Pending",
            $"report {id} to be decided");
    }

    public static string Status(JsonElement report) => report.GetProperty("status").GetString()!;

    public static string SagaState(JsonElement report) => report.GetProperty("saga").GetProperty("state").GetString()!;

    /// <summary>A user with a post that breaks R2-spam, reported and accepted by <paramref name="reporters"/> different users.</summary>
    public static async Task<(Account Target, Guid Post, List<Account> Reporters, List<JsonElement> ReportsFiled)> ReportedByAsync(int reporters, Account? target = null)
    {
        target ??= await RegisterAsync("target");
        var post = await PostAsync(target, SpamTitle, SpamContent);
        var accounts = new List<Account>();
        var filed = new List<JsonElement>();
        for (var i = 0; i < reporters; i++)
        {
            var reporter = await RegisterAsync("reporter");
            accounts.Add(reporter);
            filed.Add(await DecidedReportAsync(reporter, target.Id, post, "Advertising"));
        }
        return (target, post, accounts, filed);
    }

    // ── waiting ──────────────────────────────────────────────────────────────

    /// <summary>Polls until the condition holds. The services are eventually consistent; the tests say what "eventually" must reach.</summary>
    public static async Task<T> EventuallyAsync<T>(Func<Task<T>> read, Func<T, bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            var value = await read();
            if (condition(value)) return value;
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out after {Timeout.TotalSeconds:0}s waiting for {what}. Last value: {value}");
            await Task.Delay(150);
        }
    }
}
