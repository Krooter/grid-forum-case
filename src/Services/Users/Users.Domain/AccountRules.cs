namespace Users.Domain;

/// <summary>The rules an account's fields keep (spec/features/01-accounts.md §1). None of them needs the database.</summary>
public static class AccountRules
{
    public const int MinUsernameLength = 3;
    public const int MaxUsernameLength = 32;
    public const int MaxDisplayNameLength = 64;
    public const int MinPasswordLength = 8;

    /// <summary>Usernames are stored in lower case, so "Alice" and "alice" are one name. Nothing is trimmed.</summary>
    public static string NormaliseUsername(string? username) => (username ?? "").ToLowerInvariant();

    /// <summary>3 to 32 characters from a-z, 0-9, _ and -, checked on the normalised name.</summary>
    public static bool IsValidUsername(string username) =>
        username.Length is >= MinUsernameLength and <= MaxUsernameLength
        && username.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-');

    /// <summary>The length is all a password must have; how it is stored is not the domain's business.</summary>
    public static bool IsValidPassword(string? password) => password is { Length: >= MinPasswordLength };

    /// <summary>The display name as it is stored: without the white space around it.</summary>
    public static string NormaliseDisplayName(string? displayName) => displayName?.Trim() ?? "";

    /// <summary>1 to 64 characters that the database can store, checked on the normalised name.</summary>
    public static bool IsValidDisplayName(string displayName) =>
        displayName.Length is >= 1 and <= MaxDisplayNameLength && !displayName.Contains('\0');
}
