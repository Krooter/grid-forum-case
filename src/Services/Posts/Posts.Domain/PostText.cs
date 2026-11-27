namespace Posts.Domain;

/// <summary>
/// A title and a content that a post can have (spec/features/02-posts.md §1): the white space
/// around each is removed, the title is 1 to 200 characters and the content 1 to 5000, and both
/// can be stored. The only way to get one is <see cref="TryCreate"/>, so a post is never written
/// with a text that wasn't checked.
/// </summary>
public sealed record PostText
{
    public const int MaxTitleLength = 200;
    public const int MaxContentLength = 5000;

    private PostText(string title, string content) => (Title, Content) = (title, content);

    public string Title { get; }
    public string Content { get; }

    /// <returns><c>null</c> when the title or the content is missing, empty, too long or can't be stored.</returns>
    public static PostText? TryCreate(string? title, string? content)
    {
        title = TextRules.Trim(title);
        content = TextRules.Trim(content);
        return TextRules.IsValid(title, MaxTitleLength) && TextRules.IsValid(content, MaxContentLength) ? new PostText(title, content) : null;
    }
}
