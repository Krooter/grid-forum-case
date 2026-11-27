using Posts.Domain;

namespace Posts.Tests;

/// <summary>
/// The domain's rules, with no database and no HTTP: what a post's title and content can be
/// (spec/features/02-posts.md §1), and what a new post and a blocked author's row hold.
/// </summary>
public class PostDomainTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);

    // ── the title and the content ────────────────────────────────────────────

    [Fact]
    public void A_title_and_a_content_within_the_limits_are_a_posts_text()
    {
        var text = PostText.TryCreate("Tempo in the Adagio", "Too fast for my taste");

        Assert.NotNull(text);
        Assert.Equal("Tempo in the Adagio", text.Title);
        Assert.Equal("Too fast for my taste", text.Content);
    }

    [Fact]
    public void The_white_space_around_the_title_and_the_content_is_removed()
    {
        var text = PostText.TryCreate("  A title\t", "\n Some content \r\n");

        Assert.Equal("A title", text?.Title);
        Assert.Equal("Some content", text?.Content);
    }

    [Fact]
    public void White_space_inside_the_title_and_the_content_is_kept()
    {
        var text = PostText.TryCreate("A  title", "Some\n\ncontent");

        Assert.Equal("A  title", text?.Title);
        Assert.Equal("Some\n\ncontent", text?.Content);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" \t\r\n ")]
    public void A_missing_empty_or_blank_title_or_content_is_refused(string? missing)
    {
        Assert.Null(PostText.TryCreate(missing, "content"));
        Assert.Null(PostText.TryCreate("title", missing));
    }

    [Fact]
    public void The_title_can_have_200_characters_and_not_201()
    {
        Assert.Equal(200, PostText.MaxTitleLength);
        Assert.NotNull(PostText.TryCreate(new string('t', 200), "content"));
        Assert.Null(PostText.TryCreate(new string('t', 201), "content"));
    }

    [Fact]
    public void The_content_can_have_5000_characters_and_not_5001()
    {
        Assert.Equal(5000, PostText.MaxContentLength);
        Assert.NotNull(PostText.TryCreate("title", new string('c', 5000)));
        Assert.Null(PostText.TryCreate("title", new string('c', 5001)));
    }

    [Fact]
    public void The_length_is_checked_after_the_white_space_around_is_removed()
    {
        var text = PostText.TryCreate($"  {new string('t', 200)}  ", $"\n{new string('c', 5000)}\n");

        Assert.Equal(200, text?.Title.Length);
        Assert.Equal(5000, text?.Content.Length);
    }

    [Fact]
    public void A_character_is_a_code_point_not_a_UTF_16_unit()
    {
        // "𝄞" is one character and two UTF-16 units: 200 of them are a title of 200 characters.
        var clefs = string.Concat(Enumerable.Repeat("𝄞", 200));
        Assert.Equal(400, clefs.Length);

        Assert.NotNull(PostText.TryCreate(clefs, string.Concat(Enumerable.Repeat("𝄞", 5000))));
        Assert.Null(PostText.TryCreate(clefs + "𝄞", "content"));
        Assert.Null(PostText.TryCreate("title", string.Concat(Enumerable.Repeat("𝄞", 5001))));
    }

    [Theory]
    [InlineData("A title\0", "Some content")]
    [InlineData("A\0title", "Some content")]
    [InlineData("A title", "Some\0content")]
    [InlineData("A title", "\0")]
    public void A_text_with_a_NUL_character_is_refused_because_the_database_cannot_store_it(string title, string content)
    {
        Assert.Null(PostText.TryCreate(title, content));
    }

    // ── the post ─────────────────────────────────────────────────────────────

    [Fact]
    public void A_new_post_has_its_author_its_text_and_one_time_for_created_and_changed()
    {
        var author = Guid.NewGuid();

        var post = Post.Create(author, "clara", PostText.TryCreate(" Great deal ", "Buy now!")!, Now);

        Assert.NotEqual(Guid.Empty, post.Id);
        Assert.Equal(author, post.AuthorId);
        Assert.Equal("clara", post.AuthorName);
        Assert.Equal("Great deal", post.Title);
        Assert.Equal("Buy now!", post.Content);
        Assert.Equal(Now, post.CreatedAt);
        Assert.Equal(Now, post.UpdatedAt);
    }

    [Fact]
    public void Two_new_posts_have_different_ids_and_the_later_one_sorts_after_the_earlier()
    {
        var text = PostText.TryCreate("title", "content")!;

        var first = Post.Create(Guid.NewGuid(), "clara", text, Now);
        var sameMoment = Post.Create(Guid.NewGuid(), "clara", text, Now);
        var later = Post.Create(Guid.NewGuid(), "clara", text, Now.AddMilliseconds(1)); // the id starts with the time, to the millisecond

        Assert.NotEqual(first.Id, sameMoment.Id);
        // As PostgreSQL orders a uuid: by its bytes, which is the order of its text.
        Assert.True(string.CompareOrdinal(first.Id.ToString(), later.Id.ToString()) < 0);
        Assert.True(string.CompareOrdinal(sameMoment.Id.ToString(), later.Id.ToString()) < 0);
    }

    [Fact]
    public void A_post_is_written_by_its_author_and_by_nobody_else()
    {
        var author = Guid.NewGuid();
        var post = Post.Create(author, "clara", PostText.TryCreate("title", "content")!, Now);

        Assert.True(post.IsWrittenBy(author));
        Assert.False(post.IsWrittenBy(Guid.NewGuid()));
    }

    // ── the blocked author ───────────────────────────────────────────────────

    [Fact]
    public void A_blocked_authors_row_is_identified_by_the_account()
    {
        var account = Guid.NewGuid();

        var blocked = BlockedAuthor.Since(account, Now);

        Assert.Equal(account, blocked.Id);
        Assert.Equal(account, blocked.UserId);
        Assert.Equal(Now, blocked.BlockedAt);
        Assert.Equal(blocked, BlockedAuthor.Since(account, Now.AddHours(1))); // the same account is the same row
    }
}
