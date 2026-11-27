using Forum.Contracts;
using Forum.EventBus;
using Users.Domain;

namespace Users.Application;

/// <summary>
/// Applies the block that reports-service decided on (spec/features/01-accounts.md §5, D-09). It
/// runs in the transaction that holds the message's inbox row, so that row, the status change and
/// the reply commit together.
/// </summary>
public sealed class BlockUserHandler(IAccountRepository accounts, IEventBus eventBus, TimeProvider clock) : IMessageHandler<BlockUser>
{
    public const string UserNotFound = "user-not-found";
    public const string ProtectedAccount = "protected-account";

    public async Task HandleAsync(BlockUser message, MessageContext context, CancellationToken cancellationToken)
    {
        var now = clock.UtcNowAsStored();

        // Locked before deciding: two commands for one account, or a command and an unblock,
        // are handled one after the other (C-05).
        var account = await accounts.LockAsync(message.UserId, now, cancellationToken);

        // The replies belong to the report that asked: they carry the command's correlation id.
        if (account is null)
        {
            eventBus.Publish(new UserBlockFailed(message.UserId, message.ReportId, UserNotFound), context.CorrelationId);
            return;
        }

        // A second command for a blocked account changes nothing and answers with what is stored,
        // which is what makes the handler safe to repeat under a new message id (C-04).
        if (account.Block(message.Reason, now) is BlockOutcome.ProtectedAccount)
        {
            eventBus.Publish(new UserBlockFailed(message.UserId, message.ReportId, ProtectedAccount), context.CorrelationId);
            return;
        }

        eventBus.Publish(new UserBlocked(account.Id, account.BlockedReason!, account.BlockedAt!.Value.AsMoment()), context.CorrelationId);
    }
}
