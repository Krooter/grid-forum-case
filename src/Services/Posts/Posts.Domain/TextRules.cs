namespace Posts.Domain;

/// <summary>
/// The text rules a post's title and content and a reply's content share (spec/features/02-posts.md
/// §1, §2): the white space around the text is removed, the length is counted in code points, and
/// the text must be storable.
/// </summary>
internal static class TextRules
{
    public static string Trim(string? text) => text?.Trim() ?? "";

    public static bool IsValid(string text, int maxLength)
    {
        var length = Characters(text);
        return length >= 1 && length <= maxLength && IsStorable(text);
    }

    /// <summary>
    /// A character is a Unicode code point, not a UTF-16 unit: the count PostgreSQL's
    /// <c>char_length</c> gives, so what passes here passes the tables' check constraints.
    /// </summary>
    private static int Characters(string text) => text.EnumerateRunes().Count();

    /// <summary>PostgreSQL's text type can't hold the NUL character.</summary>
    private static bool IsStorable(string text) => !text.Contains('\0');
}
