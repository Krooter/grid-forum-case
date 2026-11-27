using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Posts.Domain;

namespace Posts.Infrastructure.Configurations;

public sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> post)
    {
        // The limits of 02 §1 again, as the database counts them: char_length counts code points, like PostText.
        post.ToTable("posts", table =>
        {
            table.HasCheckConstraint("ck_posts_title_length", "char_length(title) BETWEEN 1 AND 200");
            table.HasCheckConstraint("ck_posts_content_length", "char_length(content) BETWEEN 1 AND 5000");
        });
        post.HasKey(p => p.Id);
        post.Property(p => p.Id).ValueGeneratedNever();
        post.Ignore(p => p.LastActivityAt); // computed from last_reply_at and created_at (02 §1)

        // GET /posts orders by coalesce(last_reply_at, created_at) (02 §1): an expression no column
        // index serves, and an index on it would need SQL in a migration (C-09). The list is at most
        // 100 rows of a prototype's table, sorted in memory by PostgreSQL.

        // GET /posts?authorId=
        post.HasIndex(p => new { p.AuthorId, p.CreatedAt, p.Id }).IsDescending(false, true, true).HasDatabaseName("ix_posts_author");
    }
}

public sealed class ReplyConfiguration : IEntityTypeConfiguration<Reply>
{
    public void Configure(EntityTypeBuilder<Reply> reply)
    {
        // 02 §2: the content's limit, as the database counts it, like ReplyText.
        reply.ToTable("replies", table => table.HasCheckConstraint("ck_replies_content_length", "char_length(content) BETWEEN 1 AND 5000"));
        reply.HasKey(r => r.Id);
        reply.Property(r => r.Id).ValueGeneratedNever();

        // A reply to a post that doesn't exist, or is deleted at the same moment, is refused here,
        // not by a read of the post first (C-05, D-24); deleting a post deletes its replies.
        reply.HasOne<Post>().WithMany().HasForeignKey(r => r.PostId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_replies_post");

        // GET /posts/{id}/replies: oldest first; the id breaks a tie. It also serves the foreign key.
        reply.HasIndex(r => new { r.PostId, r.CreatedAt, r.Id }).HasDatabaseName("ix_replies_post");
    }
}

public sealed class BlockedAuthorConfiguration : IEntityTypeConfiguration<BlockedAuthor>
{
    public void Configure(EntityTypeBuilder<BlockedAuthor> blockedAuthor)
    {
        blockedAuthor.ToTable("blocked_authors");
        // The primary key makes a repeated UserBlocked, or two at the same moment, one row (C-04, C-05).
        blockedAuthor.HasKey(b => b.Id);
        blockedAuthor.Property(b => b.Id).HasColumnName("user_id").ValueGeneratedNever();
        blockedAuthor.Ignore(b => b.UserId);
    }
}
