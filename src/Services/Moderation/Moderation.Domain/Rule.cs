using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Forum.Common.Domain;

namespace Moderation.Domain;

/// <summary>
/// A forum rule (spec/features/05-moderation.md §1). The entity keeps what a valid rule is, and
/// knows whether a post contains one of its keywords.
/// </summary>
public sealed partial class Rule : Entity<string>, IAggregateRoot
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 2000;
    public const int MaxKeywords = 50;
    public const int MaxKeywordLength = 100;

    // The code is the rule's address in PUT and DELETE /rules/{code}, so it stays to characters a path takes as they are.
    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z")] // \z, not $: $ also matches before a final line break
    private static partial Regex CodePattern();

    private Rule() { } // EF Core

    /// <summary>The rule's id is its code.</summary>
    public string Code => Id;
    public string Title { get; private set; } = "";
    public string Description { get; private set; } = "";
    public IReadOnlyList<string> Keywords { get; private set; } = [];
    public bool Active { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>A code is 1 to 64 letters, digits, '.', '_' or '-'.</summary>
    public static bool IsValidCode([NotNullWhen(true)] string? code) => code is not null && CodePattern().IsMatch(code);

    /// <summary>
    /// The rule these values describe, with the title, the description and the keywords trimmed;
    /// <c>null</c> when they aren't a valid rule: a code as <see cref="IsValidCode"/> has it, a title
    /// of 1 to 200 characters, a description of 1 to 2000, and at most 50 keywords of 1 to 100
    /// characters each. A rule has no keywords and is active unless it says otherwise.
    /// </summary>
    public static Rule? Create(string? code, string? title, string? description, IEnumerable<string?>? keywords, bool? active, DateTime now)
    {
        title = title?.Trim() ?? "";
        description = description?.Trim() ?? "";
        var trimmed = (keywords ?? []).Select(keyword => keyword?.Trim() ?? "").ToArray();

        if (!IsValidCode(code)) return null;
        if (title.Length is 0 or > MaxTitleLength || description.Length is 0 or > MaxDescriptionLength) return null;
        if (trimmed.Length > MaxKeywords || trimmed.Any(keyword => keyword.Length is 0 or > MaxKeywordLength)) return null;
        if (!trimmed.Append(title).Append(description).All(IsStorable)) return null;

        return new Rule
        {
            Id = code, Title = title, Description = description, Keywords = trimmed,
            Active = active ?? true, CreatedAt = now, UpdatedAt = now,
        };
    }

    /// <summary>
    /// The first keyword of this rule that the title or the content contains, as a substring and
    /// ignoring case; <c>null</c> when neither contains one (05 §2).
    /// </summary>
    public string? KeywordIn(string title, string content) =>
        Keywords.FirstOrDefault(keyword =>
            !string.IsNullOrWhiteSpace(keyword)
            && (title.Contains(keyword, StringComparison.OrdinalIgnoreCase) || content.Contains(keyword, StringComparison.OrdinalIgnoreCase)));

    // PostgreSQL's text type can't hold the NUL character: text with one is not a rule, instead of a failure when it is saved.
    private static bool IsStorable(string text) => !text.Contains('\0');
}
