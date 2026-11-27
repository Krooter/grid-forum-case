using Forum.Persistence;
using Microsoft.EntityFrameworkCore;
using Reports.Application;
using Reports.Domain;

namespace Reports.Infrastructure.Repositories;

public sealed class ReportRepository(ReportsDbContext db) : IReportRepository
{
    public Task<Report?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Reports.AsNoTracking().SingleOrDefaultAsync(report => report.Id == id, cancellationToken);

    public Task<ReportSaga?> FindSagaAsync(Guid reportId, CancellationToken cancellationToken) =>
        db.Sagas.AsNoTracking()
            .Include(saga => saga.History.OrderBy(step => step.Id))
            .SingleOrDefaultAsync(saga => saga.Id == reportId, cancellationToken);

    public async Task<IReadOnlyList<Report>> ListAsync(Guid? reporterId, Guid? reportedUserId, ReportStatus? status, CancellationToken cancellationToken)
    {
        var query = db.Reports.AsNoTracking();
        if (reporterId is not null) query = query.Where(report => report.ReporterId == reporterId);
        if (reportedUserId is not null) query = query.Where(report => report.ReportedUserId == reportedUserId);
        if (status is not null) query = query.Where(report => report.Status == status);
        return await query.OrderByDescending(report => report.CreatedAt).ThenByDescending(report => report.Id).Take(500).ToListAsync(cancellationToken);
    }

    public Task<Guid?> FindLiveReportIdAsync(Guid reporterId, Guid reportedUserId, CancellationToken cancellationToken) =>
        db.Reports
            .Where(report => report.ReporterId == reporterId && report.ReportedUserId == reportedUserId
                             && (report.Status == ReportStatus.Pending || report.Status == ReportStatus.Accepted))
            .Select(report => (Guid?)report.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(Report report, ReportSaga saga)
    {
        db.Reports.Add(report);
        db.Sagas.Add(saga);
    }

    public async Task<(Report Report, ReportSaga Saga)?> LockAsync(Guid reportId, DateTime now, CancellationToken cancellationToken)
    {
        // The lock first, then the read: the entities are loaded with the saga row held (D-22).
        if (!await db.Sagas.Where(saga => saga.Id == reportId).LockAsync(saga => saga.UpdatedAt, now, cancellationToken)) return null;

        var saga = await db.Sagas.SingleAsync(saga => saga.Id == reportId, cancellationToken);
        var report = await db.Reports.SingleAsync(report => report.Id == reportId, cancellationToken);
        return (report, saga);
    }

    public async Task<IReadOnlyList<ReportSaga>> LockSagasWaitingForBlockAsync(Guid reportedUserId, DateTime now, CancellationToken cancellationToken)
    {
        var waiting = db.Sagas.Where(saga => saga.State == SagaState.BlockingUser
                                             && db.Reports.Any(report => report.Id == saga.Id && report.ReportedUserId == reportedUserId));
        await waiting.LockAsync(saga => saga.UpdatedAt, now, cancellationToken);
        return await waiting.ToListAsync(cancellationToken);
    }

    public Task<int> CountAcceptedAsync(Guid reportedUserId, CancellationToken cancellationToken) =>
        db.Reports.CountAsync(report => report.ReportedUserId == reportedUserId && report.Status == ReportStatus.Accepted, cancellationToken);

    public async Task<IReadOnlyList<Report>> AcceptedOnAsync(Guid reportedUserId, CancellationToken cancellationToken) =>
        await db.Reports.Where(report => report.ReportedUserId == reportedUserId && report.Status == ReportStatus.Accepted).ToListAsync(cancellationToken);
}

public sealed class ReportedUserRepository(ReportsDbContext db, IDbContextFactory<ReportsDbContext> contexts) : IReportedUserRepository
{
    public Task<ReportedUser?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        db.ReportedUsers.AsNoTracking().SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);

    public async Task<IReadOnlyList<ReportedUser>> ListAsync(CancellationToken cancellationToken) =>
        await db.ReportedUsers.AsNoTracking().OrderByDescending(user => user.AcceptedReports).ThenBy(user => user.Id).ToListAsync(cancellationToken);

    public Task<bool> IsBlockedAsync(Guid userId, CancellationToken cancellationToken) =>
        db.ReportedUsers.AnyAsync(user => user.Id == userId && user.BlockedAt != null, cancellationToken);

    public async Task<ReportedUser> LockAsync(Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        var row = db.ReportedUsers.Where(user => user.Id == userId);
        if (!await row.LockAsync(user => user.UpdatedAt, now, cancellationToken))
        {
            await EnsureExistsAsync(userId, now, cancellationToken);
            await row.LockAsync(user => user.UpdatedAt, now, cancellationToken);
        }

        return await row.SingleAsync(cancellationToken);
    }

    /// <summary>
    /// "Insert unless it exists" (D-22): an insert on a second context, in its own short transaction,
    /// so that losing the race to another insert doesn't abort the caller's transaction. An empty
    /// row that outlives a rolled-back caller is harmless: it counts nothing.
    /// </summary>
    private async Task EnsureExistsAsync(Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        await using var other = await contexts.CreateDbContextAsync(cancellationToken);
        other.ReportedUsers.Add(ReportedUser.For(userId, now));
        try
        {
            await other.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUniqueViolation(exception, out _))
        {
            // Someone else created the row at the same moment; that is the outcome wanted.
        }
    }
}
