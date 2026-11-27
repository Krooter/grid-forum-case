namespace Posts.API.Models;

/// <summary>
/// The body of <c>POST /posts</c> and <c>PUT /posts/{id}</c>. The author isn't in it: it is the
/// caller, from the token (spec/features/02-posts.md §1). Both fields are nullable so that a missing
/// one is answered as <c>invalid-post</c>, like an empty one.
/// </summary>
public sealed record PostRequest(string? Title, string? Content);
