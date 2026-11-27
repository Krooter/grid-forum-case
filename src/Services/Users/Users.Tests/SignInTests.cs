using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Users.Tests;

/// <summary>Signing in: spec/features/01-accounts.md §2.</summary>
[Collection(UsersCollection.Name)]
public class SignInTests(UsersApp app)
{
    [Fact]
    public async Task The_right_password_answers_a_token_its_lifetime_and_the_account()
    {
        var account = await app.RegisteredAsync(displayName: "Grace Hopper");

        var response = await app.LoginAsync(account.Username, account.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await UsersApp.JsonAsync(response);
        Assert.Equal(["accessToken", "expiresIn", "user"], body.EnumerateObject().Select(property => property.Name));
        Assert.False(string.IsNullOrEmpty(body.GetProperty("accessToken").GetString()));
        Assert.Equal(3600, body.GetProperty("expiresIn").GetInt32()); // 60 minutes by default
        var user = body.GetProperty("user");
        UsersApp.AssertAccountShape(user);
        Assert.Equal(account.Id, user.GetProperty("id").GetGuid());
        Assert.Equal(account.Username, user.GetProperty("username").GetString());
        Assert.Equal("Grace Hopper", user.GetProperty("displayName").GetString());
        Assert.Equal("user", user.GetProperty("role").GetString());
        Assert.Equal("Active", user.GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_token_carries_the_account_id_the_username_and_the_role_and_lasts_60_minutes()
    {
        var account = await app.RegisteredAsync();
        var before = DateTime.UtcNow;

        var token = new JsonWebToken(await app.TokenAsync(account.Username, account.Password));

        Assert.Equal("HS256", token.Alg);
        Assert.Equal("forum", token.Issuer);
        Assert.Equal(["forum"], token.Audiences);
        Assert.Equal(account.Id.ToString(), token.Subject);
        Assert.Equal(account.Username, token.GetClaim("name").Value);
        Assert.Equal("user", token.GetClaim("role").Value);
        Assert.InRange(token.ValidTo, before.AddMinutes(60).AddSeconds(-5), DateTime.UtcNow.AddMinutes(60).AddSeconds(5));
    }

    [Fact]
    public async Task The_token_makes_the_caller_a_logged_in_user()
    {
        var account = await app.RegisteredAsync();

        var client = await app.SignedInAsync(account);

        var me = await client.GetFromJsonAsync<JsonElement>("/users/me");
        Assert.Equal(account.Id, me.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task The_lifetime_of_the_token_follows_the_configuration()
    {
        var account = await app.RegisteredAsync();
        await using var fiveMinutes = app.NewService(("Jwt:LifetimeMinutes", "5"));
        var before = DateTime.UtcNow;

        var body = await UsersApp.JsonAsync(await app.LoginAsync(account.Username, account.Password, fiveMinutes));

        Assert.Equal(300, body.GetProperty("expiresIn").GetInt32());
        var token = new JsonWebToken(body.GetProperty("accessToken").GetString());
        Assert.InRange(token.ValidTo, before.AddMinutes(5).AddSeconds(-5), DateTime.UtcNow.AddMinutes(5).AddSeconds(5));
    }

    [Fact]
    public async Task The_username_is_matched_in_lower_case()
    {
        var account = await app.RegisteredAsync();

        var response = await app.LoginAsync(account.Username.ToUpperInvariant(), account.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("wrong-password")]
    [InlineData("CORRECT-HORSE-BATTERY")]
    [InlineData("correct-horse-batter")]
    [InlineData("")]
    [InlineData(null)]
    public async Task A_wrong_password_is_refused(string? password)
    {
        var account = await app.RegisteredAsync();

        var response = await app.LoginAsync(account.Username, password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid-credentials", await UsersApp.ErrorCodeAsync(response));
    }

    [Theory]
    [InlineData("nobody-by-this-name")]
    [InlineData("")]
    [InlineData(null)]
    public async Task An_unknown_username_is_refused_with_the_same_answer_as_a_wrong_password(string? username)
    {
        var response = await app.LoginAsync(username, UsersApp.Password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid-credentials", await UsersApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_blocked_account_cannot_sign_in()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id);

        var response = await app.LoginAsync(account.Username, account.Password);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("account-blocked", await UsersApp.ErrorCodeAsync(response));
        Assert.DoesNotContain("accessToken", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_wrong_password_on_a_blocked_account_does_not_reveal_the_block()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id);

        var response = await app.LoginAsync(account.Username, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid-credentials", await UsersApp.ErrorCodeAsync(response));
    }
}
