using System.Net;
using Forum.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Users.Infrastructure;

namespace Users.Tests;

/// <summary>
/// The support account created at startup from Seed:SupportUsername, Seed:SupportPassword and
/// Seed:SupportDisplayName (spec/features/01-accounts.md §1). The shared service was started with all three set.
/// </summary>
[Collection(UsersCollection.Name)]
public class SupportSeedTests(UsersApp app)
{
    private async Task<IEnumerable<string>> RolesOfAsync(string username) =>
        (await app.StoredAccountsAsync(account => account.Username == username)).Select(account => account.Role);

    private async Task<List<Guid>> SupportAccountsAsync() =>
        (await app.StoredAccountsAsync(account => account.Role == "support")).Select(account => account.Id).Order().ToList();

    /// <summary>Starts another instance of the service on the same database, which runs its seed.</summary>
    private static void Start(ServiceFactory<Program, UsersDbContext> service) => service.CreateClient().Dispose();

    [Fact]
    public async Task Startup_creates_the_support_account_from_the_seed_settings()
    {
        var response = await app.LoginAsync(UsersApp.SupportUsername, UsersApp.SupportPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await UsersApp.JsonAsync(response);
        var user = body.GetProperty("user");
        UsersApp.AssertAccountShape(user);
        Assert.Equal(UsersApp.SupportUsername, user.GetProperty("username").GetString());
        Assert.Equal(UsersApp.SupportDisplayName, user.GetProperty("displayName").GetString());
        Assert.Equal("support", user.GetProperty("role").GetString());
        Assert.Equal("Active", user.GetProperty("status").GetString());
        Assert.Equal("support", new JsonWebToken(body.GetProperty("accessToken").GetString()).GetClaim("role").Value);
    }

    [Fact]
    public async Task The_seeded_account_can_do_what_only_support_can()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id);
        var support = await app.SignedInAsync(UsersApp.SupportUsername, UsersApp.SupportPassword);

        var response = await support.PostAsync($"/users/{account.Id}/unblock", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Starting_again_leaves_the_support_account_that_exists_as_it_is()
    {
        await using var restarted = app.NewService(
            ("Seed:SupportUsername", UsersApp.SupportUsername), ("Seed:SupportPassword", "another-seed-password"));

        Start(restarted);

        Assert.Equal(["support"], await RolesOfAsync(UsersApp.SupportUsername));
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(UsersApp.SupportUsername, UsersApp.SupportPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.LoginAsync(UsersApp.SupportUsername, "another-seed-password")).StatusCode);
    }

    [Fact]
    public async Task A_seed_username_that_a_user_registered_first_is_left_alone()
    {
        var account = await app.RegisteredAsync(UsersApp.NewUsername("early-bird"));
        await using var service = app.NewService(
            ("Seed:SupportUsername", account.Username), ("Seed:SupportPassword", "another-seed-password"));

        Start(service);

        Assert.Equal(["user"], await RolesOfAsync(account.Username));
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(account.Username, account.Password)).StatusCode);
    }

    [Fact]
    public async Task The_seed_username_is_stored_in_lower_case_like_any_other()
    {
        var username = UsersApp.NewUsername("second-support");
        await using var service = app.NewService(
            ("Seed:SupportUsername", username.ToUpperInvariant()), ("Seed:SupportPassword", "another-seed-password"));

        Start(service);

        Assert.Equal(["support"], await RolesOfAsync(username));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Without_a_seed_display_name_the_username_is_shown(string? displayName)
    {
        var username = UsersApp.NewUsername("plain-support");
        var settings = new List<(string, string)> { ("Seed:SupportUsername", username), ("Seed:SupportPassword", "another-seed-password") };
        if (displayName is not null) settings.Add(("Seed:SupportDisplayName", displayName));
        await using var service = app.NewService([.. settings]);

        Start(service);

        var account = Assert.Single(await app.StoredAccountsAsync(account => account.Username == username));
        Assert.Equal(username, account.DisplayName);
    }

    [Fact]
    public async Task The_seed_display_name_is_stored_without_the_white_space_around_it()
    {
        var username = UsersApp.NewUsername("spaced-support");
        await using var service = app.NewService(
            ("Seed:SupportUsername", username), ("Seed:SupportPassword", "another-seed-password"),
            ("Seed:SupportDisplayName", "  Ana Popescu  "));

        Start(service);

        var account = Assert.Single(await app.StoredAccountsAsync(account => account.Username == username));
        Assert.Equal("Ana Popescu", account.DisplayName);
    }

    [Fact]
    public async Task A_seed_display_name_over_64_characters_stops_the_startup()
    {
        var username = UsersApp.NewUsername("long-support");
        await using var service = app.NewService(
            ("Seed:SupportUsername", username), ("Seed:SupportPassword", "another-seed-password"),
            ("Seed:SupportDisplayName", new string('n', 65)));

        var failure = Assert.Throws<InvalidOperationException>(() => Start(service));

        Assert.Contains("Seed:SupportDisplayName", failure.Message);
        Assert.Empty(await RolesOfAsync(username));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Without_both_seed_settings_no_account_is_created(bool withUsername, bool withPassword)
    {
        var username = UsersApp.NewUsername("no-seed");
        var supportAccounts = await SupportAccountsAsync();
        var settings = new List<(string, string)>();
        if (withUsername) settings.Add(("Seed:SupportUsername", username));
        if (withPassword) settings.Add(("Seed:SupportPassword", "another-seed-password"));
        await using var service = app.NewService([.. settings]);

        Start(service);

        Assert.Empty(await RolesOfAsync(username));
        Assert.Equal(supportAccounts, await SupportAccountsAsync());
    }

    [Theory]
    [InlineData("no", "another-seed-password")]            // a username of 2 characters
    [InlineData("support team", "another-seed-password")]  // a space
    [InlineData("valid-seed-name", "7-chars")]             // a password under 8 characters
    public async Task A_seed_that_breaks_the_account_rules_stops_the_startup(string username, string password)
    {
        await using var service = app.NewService(("Seed:SupportUsername", username), ("Seed:SupportPassword", password));

        var failure = Assert.Throws<InvalidOperationException>(() => Start(service));

        Assert.Contains("Seed:Support", failure.Message);
        Assert.DoesNotContain(password, failure.Message);
        Assert.Empty(await RolesOfAsync(username));
    }
}
