using Forum.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Posts.API.Models;
using Posts.Application;
using Posts.Domain;

namespace Posts.API.Controllers;

/// <summary>
/// One reply, by its id (spec/features/02-posts.md §3, D-24). Listing and adding replies are on
/// <see cref="PostsController"/>, under the post. The use cases are in <see cref="ReplyService"/>.
/// </summary>
[Route("replies")]
[Authorize]
public sealed class RepliesController(ReplyService replies) : ForumControllerBase
{
    public static readonly string InvalidReplyDetail = $"A reply needs a content of 1 to {ReplyText.MaxContentLength} characters.";

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        await replies.GetAsync(id, cancellationToken) is { } reply ? Ok(reply) : NoSuchReply();

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, ReplyRequest request, CancellationToken cancellationToken) =>
        await replies.EditAsync(id, CallerId, request.Content, cancellationToken) switch
        {
            WriteReplyResult.Saved saved => Ok(saved.Reply),
            WriteReplyResult.Invalid => BadRequest("invalid-reply", InvalidReplyDetail),
            WriteReplyResult.AccountBlocked => AccountBlocked(),
            WriteReplyResult.NotFound => NoSuchReply(),
            _ => Forbidden("not-allowed", "Only the author can change a reply."),
        };

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        await replies.DeleteAsync(id, CallerId, User.IsSupport(), cancellationToken) switch
        {
            DeleteReplyResult.Deleted => NoContent(),
            DeleteReplyResult.AccountBlocked => AccountBlocked(),
            DeleteReplyResult.NotFound => NoSuchReply(),
            _ => Forbidden("not-allowed", "Only the author or support can delete a reply."),
        };

    private IActionResult AccountBlocked() => Forbidden("account-blocked", "Your account is blocked.");

    private IActionResult NoSuchReply() => NotFound("reply-not-found", "No such reply.");
}
