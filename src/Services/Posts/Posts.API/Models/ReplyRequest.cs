namespace Posts.API.Models;

/// <summary>
/// The body of <c>POST /posts/{id}/replies</c> and <c>PUT /replies/{id}</c>. The author is the caller,
/// from the token (spec/features/02-posts.md §2). Nullable so that a missing content is answered as
/// <c>invalid-reply</c>, like an empty one.
/// </summary>
public sealed record ReplyRequest(string? Content);
