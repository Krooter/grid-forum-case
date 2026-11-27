using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Users.Tests;

/// <summary>Reading accounts and changing a display name: spec/features/01-accounts.md §3 and §4.</summary>
[Collection(UsersCollection.Name)]
public class AccountApiTests(UsersApp app)
{
    [Fact]
    public async Task The_service_reports_its_health()
    {
        var health = await app.Service.Anonymous().GetFromJsonAsync<JsonElement>("/health");

        Assert.Equal("users-service", health.GetProperty("service").GetString());
        Assert.Equal("ok", health.GetProperty("status").GetString());
    }

    // ── GET /users ───────────────────────────────────────────────────────────

    [Fact]
    public async Task The_list_has_every_account_by_username()
    {
        var zed = await app.RegisteredAsync(UsersApp.NewUsername("zed"));
        var amy = await app.RegisteredAsync(UsersApp.NewUsername("amy"));
        var digits = await app.RegisteredAsync(UsersApp.NewUsername("007"));

        var list = (await app.ClientFor(amy).GetFromJsonAsync<JsonElement>("/users")).EnumerateArray().ToList();

        var usernames = list.Select(account => account.GetProperty("username").GetString()!).ToList();
        Assert.Contains(zed.Username, usernames);
        Assert.Contains(amy.Username, usernames);
        Assert.Contains(digits.Username, usernames);
        Assert.Contains(UsersApp.SupportUsername, usernames);
        Assert.Equal(usernames.Order(StringComparer.Ordinal), usernames);
        Assert.All(list, UsersApp.AssertAccountShape);
    }

    [Fact]
    public async Task A_blocked_account_stays_in_the_list_with_its_status_reason_and_time()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id, "5 accepted reports");

        var list = await app.Service.ClientFor(Guid.NewGuid()).GetFromJsonAsync<JsonElement>("/users");

        var listed = Assert.Single(list.EnumerateArray(), a => a.GetProperty("id").GetGuid() == account.Id);
        Assert.Equal("Blocked", listed.GetProperty("status").GetString());
        Assert.Equal("5 accepted reports", listed.GetProperty("blockedReason").GetString());
        Assert.InRange(listed.GetProperty("blockedAt").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    // ── GET /users/me and GET /users/{id} ────────────────────────────────────

    [Fact]
    public async Task Me_is_the_callers_account()
    {
        var account = await app.RegisteredAsync(displayName: "Katherine Johnson");
        await app.RegisteredAsync();

        var me = await app.ClientFor(account).GetFromJsonAsync<JsonElement>("/users/me");

        UsersApp.AssertAccountShape(me);
        Assert.Equal(account.Id, me.GetProperty("id").GetGuid());
        Assert.Equal(account.Username, me.GetProperty("username").GetString());
        Assert.Equal("Katherine Johnson", me.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Me_of_a_token_without_an_account_is_not_found()
    {
        var response = await app.Service.ClientFor(Guid.NewGuid()).GetAsync("/users/me");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("user-not-found", await UsersApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Any_logged_in_user_can_read_one_account()
    {
        var account = await app.RegisteredAsync(displayName: "Dorothy Vaughan");
        var someoneElse = await app.RegisteredAsync();

        var read = await app.ClientFor(someoneElse).GetFromJsonAsync<JsonElement>($"/users/{account.Id}");

        UsersApp.AssertAccountShape(read);
        Assert.Equal(account.Id, read.GetProperty("id").GetGuid());
        Assert.Equal("Dorothy Vaughan", read.GetProperty("displayName").GetString());
        Assert.Equal("user", read.GetProperty("role").GetString());
    }

    [Fact]
    public async Task An_account_that_does_not_exist_is_not_found()
    {
        var response = await app.Service.ClientFor(Guid.NewGuid()).GetAsync($"/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("user-not-found", await UsersApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Reading_and_changing_accounts_needs_a_logged_in_user()
    {
        var account = await app.RegisteredAsync();
        var anonymous = app.Service.Anonymous();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/users/{account.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync($"/users/{account.Id}", new { displayName = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/users/{account.Id}/unblock", null)).StatusCode);
    }

    [Fact]
    public async Task A_blocked_account_can_still_read_with_the_token_it_got_before_the_block()
    {
        var account = await app.RegisteredAsync();
        var client = await app.SignedInAsync(account);
        await app.BlockAsync(account.Id);

        var me = await client.GetFromJsonAsync<JsonElement>("/users/me");

        Assert.Equal("Blocked", me.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/users")).StatusCode);
    }

    // ── PUT /users/{id} ──────────────────────────────────────────────────────

    private static Task<HttpResponseMessage> RenameAsync(HttpClient client, Guid id, string? displayName) =>
        client.PutAsJsonAsync($"/users/{id}", new { displayName });

    private async Task<string> DisplayNameAsync(Guid id) => (await app.AccountAsync(id)).GetProperty("displayName").GetString()!;

    [Fact]
    public async Task An_account_can_change_its_own_display_name()
    {
        var account = await app.RegisteredAsync(displayName: "Before");

        var response = await RenameAsync(app.ClientFor(account), account.Id, "  After  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await UsersApp.JsonAsync(response);
        UsersApp.AssertAccountShape(changed);
        Assert.Equal("After", changed.GetProperty("displayName").GetString());
        Assert.Equal(account.Username, changed.GetProperty("username").GetString());
        Assert.Equal("After", await DisplayNameAsync(account.Id));
    }

    [Fact]
    public async Task Support_can_change_the_display_name_of_any_account()
    {
        var account = await app.RegisteredAsync(displayName: "Before");
        var support = await app.SignedInAsync(UsersApp.SupportUsername, UsersApp.SupportPassword);

        var response = await RenameAsync(support, account.Id, "Renamed by support");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Renamed by support", await DisplayNameAsync(account.Id));
    }

    [Fact]
    public async Task Nobody_else_can_change_an_accounts_display_name()
    {
        var account = await app.RegisteredAsync(displayName: "Mine");
        var someoneElse = await app.RegisteredAsync();

        var response = await RenameAsync(app.ClientFor(someoneElse), account.Id, "Yours");
        var onAnUnknownAccount = await RenameAsync(app.ClientFor(someoneElse), Guid.NewGuid(), "Yours");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("not-allowed", await UsersApp.ErrorCodeAsync(response));
        Assert.Equal("not-allowed", await UsersApp.ErrorCodeAsync(onAnUnknownAccount));
        Assert.Equal("Mine", await DisplayNameAsync(account.Id));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    public async Task A_display_name_of_1_to_64_characters_is_valid(int length)
    {
        var account = await app.RegisteredAsync();

        var response = await RenameAsync(app.ClientFor(account), account.Id, new string('n', length));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new string('n', length), await DisplayNameAsync(account.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345")] // 65 characters
    public async Task A_display_name_outside_1_to_64_characters_is_refused(string? displayName)
    {
        var account = await app.RegisteredAsync(displayName: "Unchanged");

        var response = await RenameAsync(app.ClientFor(account), account.Id, displayName);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-display-name", await UsersApp.ErrorCodeAsync(response));
        Assert.Equal("Unchanged", await DisplayNameAsync(account.Id));
    }

    [Fact]
    public async Task A_blocked_account_cannot_change_its_display_name_with_a_token_from_before_the_block()
    {
        var account = await app.RegisteredAsync(displayName: "Before the block");
        var client = await app.SignedInAsync(account);
        await app.BlockAsync(account.Id);

        var response = await RenameAsync(client, account.Id, "After the block");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("account-blocked", await UsersApp.ErrorCodeAsync(response));
        Assert.Equal("Before the block", await DisplayNameAsync(account.Id));
    }

    [Fact]
    public async Task Support_can_change_the_display_name_of_a_blocked_account()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id);

        var response = await RenameAsync(app.Service.SupportClient(), account.Id, "Renamed while blocked");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await UsersApp.JsonAsync(response);
        Assert.Equal("Renamed while blocked", changed.GetProperty("displayName").GetString());
        Assert.Equal("Blocked", changed.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Changing_an_account_that_does_not_exist_is_not_found()
    {
        var response = await RenameAsync(app.Service.SupportClient(), Guid.NewGuid(), "Nobody");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("user-not-found", await UsersApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task No_response_holds_anything_about_the_password()
    {
        var account = await app.RegisteredAsync();
        var client = await app.SignedInAsync(account);
        var support = app.Service.SupportClient();
        await app.BlockAsync(account.Id);

        string[] bodies =
        [
            await (await app.RegisterAsync(UsersApp.NewUsername())).Content.ReadAsStringAsync(),
            await client.GetStringAsync("/users"),
            await client.GetStringAsync("/users/me"),
            await client.GetStringAsync($"/users/{account.Id}"),
            await (await RenameAsync(support, account.Id, "Renamed")).Content.ReadAsStringAsync(),
            await (await support.PostAsync($"/users/{account.Id}/unblock", null)).Content.ReadAsStringAsync(),
            // Without the token, whose random characters could spell anything.
            (await UsersApp.JsonAsync(await app.LoginAsync(account.Username, account.Password))).GetProperty("user").GetRawText(),
        ];

        Assert.All(bodies, body =>
        {
            Assert.Contains("\"username\"", body); // each one is an account, or holds accounts
            Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("salt", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
        });
    }
}
