using Posts.Domain;

namespace Posts.Tests;

/// <summary>A reply's content and who wrote it (spec/features/02-posts.md §2), with no database.</summary>
public class ReplyDomainTests
{
    [Fact]
    public void The_content_is_trimmed()
    {
        Assert.Equal("Agreed", ReplyText.TryCreate("  Agreed \n")!.Content);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nul \0 inside")]
    public void A_missing_empty_or_unstorable_content_is_refused(string? content)
    {
        Assert.Null(ReplyText.TryCreate(content));
    }

    [Fact]
    public void The_content_is_at_most_5000_code_points()
    {
        Assert.NotNull(ReplyText.TryCreate(new string('a', 5000)));
        Assert.Null(ReplyText.TryCreate(new string('a', 5001)));
        // 5000 emoji are 10000 UTF-16 units but 5000 characters, as PostgreSQL counts them.
        Assert.NotNull(ReplyText.TryCreate(string.Concat(Enumerable.Repeat("🎻", 5000))));
    }

    [Fact]
    public void A_new_reply_holds_its_post_author_and_times()
    {
        var post = Guid.NewGuid();
        var author = Guid.NewGuid();
        var now = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);

        var reply = Reply.Create(post, author, "clara", ReplyText.TryCreate("Agreed")!, now);

        Assert.Equal(post, reply.PostId);
        Assert.Equal("clara", reply.AuthorName);
        Assert.Equal("Agreed", reply.Content);
        Assert.Equal(now, reply.CreatedAt);
        Assert.Equal(now, reply.UpdatedAt);
        Assert.True(reply.IsWrittenBy(author));
        Assert.False(reply.IsWrittenBy(Guid.NewGuid()));
    }

    [Fact]
    public void A_new_posts_last_activity_is_its_creation()
    {
        var now = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);

        var post = Post.Create(Guid.NewGuid(), "clara", PostText.TryCreate("t", "c")!, now);

        Assert.Null(post.LastReplyAt);
        Assert.Equal(now, post.LastActivityAt);
    }
}
