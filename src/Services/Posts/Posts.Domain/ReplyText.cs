namespace Posts.Domain;

/// <summary>
/// The content a reply can have (spec/features/02-posts.md §2): checked as a post's content, 1 to
/// 5000 characters once trimmed. The only way to get one is <see cref="TryCreate"/>.
/// </summary>
public sealed record ReplyText
{
    public const int MaxContentLength = PostText.MaxContentLength;

    private ReplyText(string content) => Content = content;

    public string Content { get; }

    /// <returns><c>null</c> when the content is missing, empty, too long or can't be stored.</returns>
    public static ReplyText? TryCreate(string? content)
    {
        content = TextRules.Trim(content);
        return TextRules.IsValid(content, MaxContentLength) ? new ReplyText(content) : null;
    }
}
