using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Users.Domain;

namespace Users.Tests;

/// <summary>Registering an account: spec/features/01-accounts.md §1 and the first row of §3.</summary>
[Collection(UsersCollection.Name)]
public class RegistrationTests(UsersApp app)
{
    private readonly string _username = UsersApp.NewUsername();

    [Fact]
    public async Task Registering_creates_an_active_account_with_the_role_user()
    {
        var response = await app.RegisterAsync(_username, UsersApp.Password, "Ada Lovelace");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var account = await UsersApp.JsonAsync(response);
        UsersApp.AssertAccountShape(account);
        var id = account.GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal($"/users/{id}", response.Headers.Location?.ToString());
        Assert.Equal(_username, account.GetProperty("username").GetString());
        Assert.Equal("Ada Lovelace", account.GetProperty("displayName").GetString());
        Assert.Equal("user", account.GetProperty("role").GetString());
        Assert.Equal("Active", account.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, account.GetProperty("blockedReason").ValueKind);
        Assert.Equal(JsonValueKind.Null, account.GetProperty("blockedAt").ValueKind);

        Assert.Equal(_username, (await app.AccountAsync(id)).GetProperty("username").GetString());
    }

    [Fact]
    public async Task Registering_needs_no_token_and_the_new_account_can_sign_in()
    {
        await app.RegisteredAsync(_username);

        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(_username, UsersApp.Password)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task The_display_name_defaults_to_the_username(string? displayName)
    {
        var response = await app.RegisterAsync(_username, UsersApp.Password, displayName);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(_username, (await UsersApp.JsonAsync(response)).GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task The_display_name_defaults_to_the_username_when_the_request_leaves_it_out()
    {
        var response = await app.Service.Anonymous().PostAsJsonAsync("/users", new { username = _username, password = UsersApp.Password });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(_username, (await UsersApp.JsonAsync(response)).GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task The_username_is_stored_in_lower_case()
    {
        var response = await app.RegisterAsync(_username.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var account = await UsersApp.JsonAsync(response);
        Assert.Equal(_username, account.GetProperty("username").GetString());
        Assert.Equal(_username, account.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task A_username_is_3_to_32_letters_digits_underscores_and_hyphens()
    {
        var shortest = RandomLetters(3);
        var longest = $"a_b-0{Guid.NewGuid():N}"[..32];

        Assert.Equal(HttpStatusCode.Created, (await app.RegisterAsync(shortest)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await app.RegisterAsync(longest)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456")] // 33 characters
    [InlineData("has space")]
    [InlineData("dot.ted")]
    [InlineData("émile")]
    [InlineData("name@example.com")]
    [InlineData(" padded ")]
    [InlineData("line\nbreak")]
    public async Task A_username_outside_the_rules_is_refused(string? username)
    {
        var response = await app.RegisterAsync(username);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-username", await UsersApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_request_without_a_username_is_refused()
    {
        var response = await app.Service.Anonymous().PostAsJsonAsync("/users", new { password = UsersApp.Password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-username", await UsersApp.ErrorCodeAsync(response));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234567")]
    public async Task A_password_shorter_than_8_characters_is_refused(string? password)
    {
        var response = await app.RegisterAsync(_username, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-password", await UsersApp.ErrorCodeAsync(response));
        Assert.Empty(await app.StoredAccountsAsync(account => account.Username == _username));
    }

    [Fact]
    public async Task A_password_of_8_characters_is_enough()
    {
        Assert.Equal(HttpStatusCode.Created, (await app.RegisterAsync(_username, "12345678")).StatusCode);
    }

    [Fact]
    public async Task A_display_name_longer_than_64_characters_is_refused()
    {
        var tooLong = await app.RegisterAsync(_username, UsersApp.Password, new string('x', 65));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("invalid-display-name", await UsersApp.ErrorCodeAsync(tooLong));

        Assert.Equal(HttpStatusCode.Created, (await app.RegisterAsync(_username, UsersApp.Password, new string('x', 64))).StatusCode);
    }

    [Fact]
    public async Task A_taken_username_is_refused()
    {
        await app.RegisteredAsync(_username);

        var again = await app.RegisterAsync(_username, "another-password", "Someone else");
        var inUpperCase = await app.RegisterAsync(_username.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("username-taken", await UsersApp.ErrorCodeAsync(again));
        Assert.Equal("username-taken", await UsersApp.ErrorCodeAsync(inUpperCase));
        Assert.Single(await app.StoredAccountsAsync(account => account.Username == _username));

        // The first registration is untouched: its password still signs in, the other one doesn't.
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(_username, UsersApp.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.LoginAsync(_username, "another-password")).StatusCode);
    }

    [Fact]
    public async Task Of_many_registrations_of_one_username_at_the_same_moment_exactly_one_gets_in()
    {
        // Twenty requests race for the name. A check in the code would let several through;
        // the unique index lets one (C-05).
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => app.RegisterAsync(_username, $"password-number-{i}")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(19, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var refused in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            Assert.Equal("username-taken", await UsersApp.ErrorCodeAsync(refused));
        Assert.Single(await app.StoredAccountsAsync(account => account.Username == _username));
    }

    // ── the stored password ──────────────────────────────────────────────────

    private async Task<Account> StoredPasswordAsync(string username) =>
        Assert.Single(await app.StoredAccountsAsync(account => account.Username == username));

    [Fact]
    public async Task The_password_is_stored_as_a_salted_hash_never_in_clear()
    {
        await app.RegisteredAsync(_username);

        var stored = await StoredPasswordAsync(_username);

        Assert.Equal(32, stored.PasswordHash.Length); // SHA-256
        Assert.True(stored.PasswordSalt.Length >= 16);
        Assert.True(stored.PasswordIterations >= 100_000);
        var everything = string.Join('|', await app.StoredRowsAsync(_username));
        Assert.Contains($"username={_username}", everything); // the row was read
        Assert.DoesNotContain(UsersApp.Password, everything);
        Assert.DoesNotContain(Convert.ToHexString(Encoding.UTF8.GetBytes(UsersApp.Password)), everything, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Two_accounts_with_the_same_password_have_different_salts_and_hashes()
    {
        var first = await app.RegisteredAsync();
        var second = await app.RegisteredAsync();

        var (a, b) = (await StoredPasswordAsync(first.Username), await StoredPasswordAsync(second.Username));

        Assert.NotEqual(a.PasswordSalt, b.PasswordSalt);
        Assert.NotEqual(a.PasswordHash, b.PasswordHash);
    }

    private static string RandomLetters(int length) =>
        new(Enumerable.Range(0, length).Select(_ => (char)('a' + Random.Shared.Next(26))).ToArray());
}
