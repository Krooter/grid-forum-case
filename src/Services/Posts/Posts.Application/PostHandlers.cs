using Forum.Common.Domain;
using Forum.Contracts;
using Forum.EventBus;
using Posts.Domain;

namespace Posts.Application;

public sealed class PostHandlers(
    IPostRepository posts,
    IReplyRepository replies,
    IBlockedAuthorRepository blockedAuthors,
    IUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock) :
    IMessageHandler<ValidatePost>,
    IMessageHandler<UserBlocked>,
    IMessageHandler<UserUnblocked>
{
    private const string PostNotFound = "post-not-found";
    private const string PostNotByReportedUser = "post-not-by-reported-user";

    public async Task HandleAsync(ValidatePost message, MessageContext context, CancellationToken cancellationToken)
    {
        var reported = await FindReportedAsync(message.PostId, message.ReportedUserId, cancellationToken);

        IMessage reply = reported switch
        {
            null => new PostValidationFailed(message.ReportId, message.PostId, PostNotFound),
            { ByReportedUser: false } => new PostValidationFailed(message.ReportId, message.PostId, PostNotByReportedUser),
            var (_, title, content) => new PostValidated(message.ReportId, message.PostId, title, content),
        };

        eventBus.Publish(reply, correlationId: message.ReportId);
    }

    private async Task<(bool ByReportedUser, string Title, string Content)?> FindReportedAsync(Guid id, Guid reportedUserId, CancellationToken cancellationToken)
    {
        if (await posts.FindAsync(id, cancellationToken) is { } post) 
            return (post.IsWrittenBy(reportedUserId), post.Title, post.Content);
        
        if (await replies.FindAsync(id, cancellationToken) is not { } reply) 
            return null;
        
        var thread = await posts.FindAsync(reply.PostId, cancellationToken);
        
        return thread is null ? null : (reply.IsWrittenBy(reportedUserId), 
            $"Re: {thread.Title}", reply.Content);
    }

    public async Task HandleAsync(UserBlocked message, MessageContext context, CancellationToken cancellationToken)
    {
        blockedAuthors.Add(BlockedAuthor.Since(message.UserId, clock.GetUtcNow().UtcDateTime));
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintException)
        {
        }
    }

    public Task HandleAsync(UserUnblocked message, MessageContext context, CancellationToken cancellationToken) =>
        blockedAuthors.RemoveAsync(message.UserId, cancellationToken);
}
