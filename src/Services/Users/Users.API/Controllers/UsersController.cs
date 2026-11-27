using Forum.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Users.API.Models;
using Users.Application;
using Users.Domain;

namespace Users.API.Controllers;

/// <summary>The accounts of spec/features/01-accounts.md §3. The use cases are in <see cref="AccountService"/>.</summary>
[Route("users")]
[Authorize]
public sealed class UsersController(AccountService accounts) : ForumControllerBase
{
    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken) =>
        await accounts.RegisterAsync(request.Username, request.Password, request.DisplayName, cancellationToken) switch
        {
            RegisterResult.Registered registered => Created($"/users/{registered.Account.Id}", registered.Account),
            RegisterResult.InvalidUsername => BadRequest("invalid-username", "A username is 3 to 32 characters from a-z, 0-9, _ and -."),
            RegisterResult.InvalidPassword => BadRequest("invalid-password", $"A password is at least {AccountRules.MinPasswordLength} characters."),
            RegisterResult.InvalidDisplayName => InvalidDisplayName(),
            _ => Conflict("username-taken", "This username is taken."),
        };

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await accounts.ListAsync(cancellationToken));

    [HttpGet("me")]
    public Task<IActionResult> Me(CancellationToken cancellationToken) => Get(CallerId, cancellationToken);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        await accounts.FindAsync(id, cancellationToken) is { } account ? Ok(account) : NoSuchUser();

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Rename(Guid id, RenameRequest request, CancellationToken cancellationToken) =>
        await accounts.RenameAsync(CallerId, User.IsSupport(), id, request.DisplayName, cancellationToken) switch
        {
            RenameResult.Renamed renamed => Ok(renamed.Account),
            RenameResult.NotAllowed => Forbidden("not-allowed", "Only the account itself or support can change it."),
            RenameResult.InvalidDisplayName => InvalidDisplayName(),
            RenameResult.CallerBlocked => Forbidden("account-blocked", "Your account is blocked."),
            _ => NoSuchUser(),
        };

    [HttpPost("{id:guid}/unblock")]
    [Authorize(Policy = ForumAuth.SupportPolicy)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken cancellationToken) =>
        await accounts.UnblockAsync(id, cancellationToken) switch
        {
            UnblockResult.Unblocked unblocked => Ok(unblocked.Account),
            UnblockResult.NotBlocked => Conflict("not-blocked", "This account isn't blocked."),
            _ => NoSuchUser(),
        };

    private IActionResult InvalidDisplayName() =>
        BadRequest("invalid-display-name", $"A display name is 1 to {AccountRules.MaxDisplayNameLength} characters.");

    private IActionResult NoSuchUser() => NotFound("user-not-found", "No such account.");
}
