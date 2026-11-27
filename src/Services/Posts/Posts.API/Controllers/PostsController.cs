using Forum.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Posts.API.Models;
using Posts.Application;
using Posts.Domain;

namespace Posts.API.Controllers;

/// <summary>The HTTP API of spec/features/02-posts.md §3 and §4. The use cases are in <see cref="PostService"/>.</summary>
[Route("posts")]
[Authorize]
public sealed class PostsController(PostService posts, ReplyService replies) : ForumControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> List([FromQuery] Guid? authorId, CancellationToken cancellationToken) =>
        Ok(await posts.ListAsync(authorId, cancellationToken));

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        await posts.GetAsync(id, cancellationToken) is { } post ? Ok(post) : NoSuchPost();

    [HttpPost]
    public async Task<IActionResult> Create(PostRequest request, CancellationToken cancellationToken) =>
        await posts.CreateAsync(CallerId, User.Username(), request.Title, request.Content, cancellationToken) switch
        {
            WritePostResult.Saved saved => Created($"/posts/{saved.Post.Id}", saved.Post),
            WritePostResult.Invalid => InvalidPost(),
            _ => AccountBlocked(),
        };

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, PostRequest request, CancellationToken cancellationToken) =>
        await posts.EditAsync(id, CallerId, request.Title, request.Content, cancellationToken) switch
        {
            WritePostResult.Saved saved => Ok(saved.Post),
            WritePostResult.Invalid => InvalidPost(),
            WritePostResult.AccountBlocked => AccountBlocked(),
            WritePostResult.NotFound => NoSuchPost(),
            _ => Forbidden("not-allowed", "Only the author can change a post."),
        };

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        await posts.DeleteAsync(id, CallerId, User.IsSupport(), cancellationToken) switch
        {
            DeletePostResult.Deleted => NoContent(),
            DeletePostResult.AccountBlocked => AccountBlocked(),
            DeletePostResult.NotFound => NoSuchPost(),
            _ => Forbidden("not-allowed", "Only the author or support can delete a post."),
        };

    /// <summary>The post's replies, oldest first (02 §3).</summary>
    [HttpGet("{id:guid}/replies")]
    [AllowAnonymous]
    public async Task<IActionResult> Replies(Guid id, CancellationToken cancellationToken) =>
        await replies.ListAsync(id, cancellationToken) is { } list ? Ok(list) : NoSuchPost();

    [HttpPost("{id:guid}/replies")]
    public async Task<IActionResult> Reply(Guid id, ReplyRequest request, CancellationToken cancellationToken) =>
        await replies.CreateAsync(id, CallerId, User.Username(), request.Content, cancellationToken) switch
        {
            WriteReplyResult.Saved saved => Created($"/replies/{saved.Reply.Id}", saved.Reply),
            WriteReplyResult.Invalid => BadRequest("invalid-reply", RepliesController.InvalidReplyDetail),
            WriteReplyResult.AccountBlocked => AccountBlocked(),
            _ => NoSuchPost(),
        };

    private IActionResult InvalidPost() => BadRequest(
        "invalid-post", $"A post needs a title of 1 to {PostText.MaxTitleLength} characters and a content of 1 to {PostText.MaxContentLength} characters.");

    private IActionResult AccountBlocked() => Forbidden("account-blocked", "Your account is blocked.");

    private IActionResult NoSuchPost() => NotFound("post-not-found", "No such post.");
}
