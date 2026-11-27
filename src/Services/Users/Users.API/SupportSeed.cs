using Users.Application;
using Users.Domain;

namespace Users.API;

/// <summary>
/// Creates the one support account at startup from <c>Seed:SupportUsername</c> and
/// <c>Seed:SupportPassword</c>, when both are set and the username is free, with the display name
/// <c>Seed:SupportDisplayName</c> when that is set
/// (spec/features/01-accounts.md §1). The password comes from configuration only (C-07).
/// It is registered after the infrastructure, so the migrations have run when it starts (D-20).
/// </summary>
public sealed class SupportSeed(IConfiguration configuration, IServiceScopeFactory scopes, ILogger<SupportSeed> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var username = configuration["Seed:SupportUsername"];
        var password = configuration["Seed:SupportPassword"];
        var displayName = configuration["Seed:SupportDisplayName"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password)) return;

        await using var scope = scopes.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();

        // The seed makes an account like any other, so the rules of 01 §1 apply to it. A value that
        // breaks them is a configuration mistake, and stopping here shows it at once. Whether the
        // username is free is the unique index's answer, also when two instances start together.
        switch (await accounts.CreateSupportAccountAsync(username, password, displayName, cancellationToken))
        {
            case CreateSupportResult.InvalidUsername:
                throw new InvalidOperationException("Seed:SupportUsername isn't a valid username: 3 to 32 characters from a-z, 0-9, _ and -.");
            case CreateSupportResult.InvalidPassword:
                throw new InvalidOperationException($"Seed:SupportPassword is too short: at least {AccountRules.MinPasswordLength} characters.");
            case CreateSupportResult.InvalidDisplayName:
                throw new InvalidOperationException($"Seed:SupportDisplayName isn't a valid display name: at most {AccountRules.MaxDisplayNameLength} characters.");
            case CreateSupportResult.Created:
                logger.LogInformation("Created the support account {Username}", AccountRules.NormaliseUsername(username));
                break;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
