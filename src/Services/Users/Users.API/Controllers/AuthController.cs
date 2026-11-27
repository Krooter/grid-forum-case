using Forum.Web;
using Microsoft.AspNetCore.Mvc;
using Users.API.Models;
using Users.Application;

namespace Users.API.Controllers;

/// <summary>Signing in (spec/features/01-accounts.md §2).</summary>
[Route("auth")]
public sealed class AuthController(AccountService accounts, IConfiguration configuration) : ForumControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        switch (await accounts.SignInAsync(request.Username, request.Password, cancellationToken))
        {
            case LoginResult.SignedIn { Account: var account }:
                // The token is this layer's part: it is signed with the key every service checks it with (D-12).
                var lifetime = TimeSpan.FromMinutes(configuration.GetValue("Jwt:LifetimeMinutes", 60));
                return Ok(new LoginResponse(
                    ForumAuth.IssueToken(configuration, account.Id, account.Username, account.Role, lifetime),
                    (int)lifetime.TotalSeconds,
                    account));
            case LoginResult.AccountBlocked:
                return Forbidden("account-blocked", "This account is blocked.");
            default:
                return Unauthorized("invalid-credentials", "Wrong username or password.");
        }
    }
}
