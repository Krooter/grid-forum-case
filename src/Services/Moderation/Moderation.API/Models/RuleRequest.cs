namespace Moderation.API.Models;

/// <summary>The body of <c>POST /rules</c> and <c>PUT /rules/{code}</c>. Every field may be missing: what a valid rule is, is the domain's decision.</summary>
public sealed record RuleRequest(string? Code, string? Title, string? Description, string?[]? Keywords, bool? Active);
