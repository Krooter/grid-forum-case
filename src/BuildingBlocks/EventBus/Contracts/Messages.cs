using Forum.EventBus;

namespace Forum.Contracts;


// ── users-service ────────────────────────────────────────────────────────────

/// <summary>Command, reports → users: block the account. Answered by <see cref="UserBlocked"/> or <see cref="UserBlockFailed"/>.</summary>
public sealed record BlockUser(Guid UserId, Guid ReportId, string Reason) : IMessage;

/// <summary>Event: the account is blocked. Published again, unchanged, when the account was blocked already.</summary>
public sealed record UserBlocked(Guid UserId, string Reason, DateTimeOffset BlockedAt) : IMessage;

/// <summary>Event: the block that the report asked for wasn't applied.</summary>
public sealed record UserBlockFailed(Guid UserId, Guid ReportId, string Reason) : IMessage;

/// <summary>Event: support lifted the block.</summary>
public sealed record UserUnblocked(Guid UserId, DateTimeOffset UnblockedAt) : IMessage;

// ── posts-service ────────────────────────────────────────────────────────────

/// <summary>Command, reports → posts: does the post exist, and is it by the reported user?</summary>
public sealed record ValidatePost(Guid ReportId, Guid PostId, Guid ReportedUserId) : IMessage;

/// <summary>Event: the post is by the reported user. Carries the text, so moderation doesn't have to ask for it.</summary>
public sealed record PostValidated(Guid ReportId, Guid PostId, string Title, string Content) : IMessage;

/// <summary>Event: the report doesn't point at a post by the reported user. Reason: <c>post-not-found</c> or <c>post-not-by-reported-user</c>.</summary>
public sealed record PostValidationFailed(Guid ReportId, Guid PostId, string Reason) : IMessage;

// ── moderation-service ───────────────────────────────────────────────────────

/// <summary>Command, reports → moderation: check the post against the forum rules.</summary>
public sealed record AssessReport(Guid ReportId, Guid PostId, string PostTitle, string PostContent, string ReportReason) : IMessage;

/// <summary>Event: the verdict. <see cref="Assessor"/> is <c>claude</c> or <c>keywords</c>.</summary>
public sealed record ReportAssessed(Guid ReportId, bool IsViolation, string? RuleCode, string Rationale, string Assessor) : IMessage;
