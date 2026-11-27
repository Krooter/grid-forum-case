using Users.Domain;

namespace Users.Tests;

/// <summary>
/// The rules the domain keeps without a database: spec/features/01-accounts.md §1 (the fields of an
/// account) and §5 (blocking and unblocking).
/// </summary>
public class AccountTests
{
    private static readonly DateTime Earlier = new(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 1, 2, 10, 30, 0, DateTimeKind.Utc);
    private static readonly StoredPassword Password = new([1, 2, 3], [4, 5, 6], 1000);

    private static Account User(string username = "ada", string displayName = "Ada Lovelace") =>
        Account.Register(username, displayName, Password, Earlier);

    private static Account Blocked(string reason = "5 accepted reports")
    {
        var account = User();
        account.Block(reason, Earlier);
        return account;
    }

    // ── the fields ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("abc")]
    [InlineData("a_b-0")]
    [InlineData("abcdefghijklmnopqrstuvwxyz012345")] // 32 characters
    public void A_username_of_3_to_32_lower_case_letters_digits_underscores_and_hyphens_is_valid(string username) =>
        Assert.True(AccountRules.IsValidUsername(username));

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456")] // 33 characters
    [InlineData("Alice")] // upper case is valid only once it is normalised
    [InlineData("has space")]
    [InlineData("dot.ted")]
    [InlineData("émile")]
    [InlineData(" padded ")]
    [InlineData("line\nbreak")]
    public void A_username_outside_the_rules_is_not_valid(string username) =>
        Assert.False(AccountRules.IsValidUsername(username));

    [Theory]
    [InlineData("Alice", "alice")]
    [InlineData("ALICE-01", "alice-01")]
    [InlineData(" Alice ", " alice ")] // nothing is trimmed
    [InlineData(null, "")]
    public void A_username_is_normalised_to_lower_case_and_not_trimmed(string? given, string normalised) =>
        Assert.Equal(normalised, AccountRules.NormaliseUsername(given));

    [Theory]
    [InlineData("  Ada  ", "Ada")]
    [InlineData("\tAda Lovelace\n", "Ada Lovelace")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void A_display_name_loses_the_white_space_around_it(string? given, string normalised) =>
        Assert.Equal(normalised, AccountRules.NormaliseDisplayName(given));

    [Theory]
    [InlineData(1, true)]
    [InlineData(64, true)]
    [InlineData(0, false)]
    [InlineData(65, false)]
    public void A_display_name_is_1_to_64_characters(int length, bool valid) =>
        Assert.Equal(valid, AccountRules.IsValidDisplayName(new string('n', length)));

    [Fact]
    public void A_display_name_the_database_cannot_store_is_not_valid() =>
        Assert.False(AccountRules.IsValidDisplayName("nul\0inside"));

    [Theory]
    [InlineData("12345678", true)]
    [InlineData("1234567", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_password_is_at_least_8_characters(string? password, bool valid) =>
        Assert.Equal(valid, AccountRules.IsValidPassword(password));

    // ── creating an account ──────────────────────────────────────────────────

    [Fact]
    public void Registering_creates_an_active_user_with_the_stored_password()
    {
        var account = Account.Register("ada", "Ada Lovelace", Password, Now);

        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal("ada", account.Username);
        Assert.Equal("Ada Lovelace", account.DisplayName);
        Assert.Equal("user", account.Role);
        Assert.False(account.IsSupport);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Null(account.BlockedReason);
        Assert.Null(account.BlockedAt);
        Assert.Equal(Now, account.CreatedAt);
        Assert.Equal(Now, account.UpdatedAt);
        Assert.Same(Password.Hash, account.Password.Hash);
        Assert.Same(Password.Salt, account.Password.Salt);
        Assert.Equal(1000, account.Password.Iterations);
    }

    [Fact]
    public void The_support_account_has_the_role_support_and_the_display_name_it_was_given()
    {
        var account = Account.Support("maria", "Maria Ionescu", Password, Now);

        Assert.Equal("support", account.Role);
        Assert.True(account.IsSupport);
        Assert.Equal("Maria Ionescu", account.DisplayName);
        Assert.Equal(AccountStatus.Active, account.Status);
    }

    [Fact]
    public void An_account_cannot_be_created_with_a_name_that_breaks_the_rules()
    {
        Assert.Throws<ArgumentException>(() => Account.Register("Ada", "Ada Lovelace", Password, Now));
        Assert.Throws<ArgumentException>(() => Account.Register("ada", "", Password, Now));
        Assert.Throws<ArgumentException>(() => Account.Register("ada", new string('n', 65), Password, Now));
        Assert.Throws<ArgumentException>(() => Account.Support("no", "No", Password, Now));
        Assert.Throws<ArgumentException>(() => Account.Register("ada", "Ada", new StoredPassword([1], [2], 0), Now));
    }

    // ── blocking and unblocking ──────────────────────────────────────────────

    [Fact]
    public void Blocking_an_active_user_sets_the_status_the_reason_and_the_time()
    {
        var account = User();

        var outcome = account.Block("5 accepted reports", Now);

        Assert.Equal(BlockOutcome.Blocked, outcome);
        Assert.True(account.IsBlocked);
        Assert.Equal(AccountStatus.Blocked, account.Status);
        Assert.Equal("5 accepted reports", account.BlockedReason);
        Assert.Equal(Now, account.BlockedAt);
        Assert.Equal(Now, account.UpdatedAt);
    }

    [Fact]
    public void Blocking_a_blocked_account_keeps_the_first_reason_and_time()
    {
        var account = Blocked("5 accepted reports");

        var outcome = account.Block("6 accepted reports", Now);

        Assert.Equal(BlockOutcome.AlreadyBlocked, outcome);
        Assert.Equal("5 accepted reports", account.BlockedReason);
        Assert.Equal(Earlier, account.BlockedAt);
        Assert.Equal(Earlier, account.UpdatedAt);
    }

    [Fact]
    public void A_support_account_cannot_be_blocked()
    {
        var support = Account.Support("maria", "Maria Ionescu", Password, Earlier);

        var outcome = support.Block("5 accepted reports", Now);

        Assert.Equal(BlockOutcome.ProtectedAccount, outcome);
        Assert.False(support.IsBlocked);
        Assert.Null(support.BlockedReason);
        Assert.Null(support.BlockedAt);
        Assert.Equal(Earlier, support.UpdatedAt);
    }

    [Fact]
    public void Unblocking_makes_the_account_active_and_clears_the_reason_and_the_time()
    {
        var account = Blocked();

        var lifted = account.Unblock(Now);

        Assert.True(lifted);
        Assert.False(account.IsBlocked);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Null(account.BlockedReason);
        Assert.Null(account.BlockedAt);
        Assert.Equal(Now, account.UpdatedAt);
    }

    [Fact]
    public void Unblocking_an_active_account_changes_nothing()
    {
        var account = User();

        var lifted = account.Unblock(Now);

        Assert.False(lifted);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(Earlier, account.UpdatedAt);
    }

    [Fact]
    public void An_unblocked_account_can_be_blocked_again_with_a_new_reason_and_time()
    {
        var account = Blocked("first block");
        account.Unblock(Earlier.AddHours(1));

        var outcome = account.Block("second block", Now);

        Assert.Equal(BlockOutcome.Blocked, outcome);
        Assert.Equal("second block", account.BlockedReason);
        Assert.Equal(Now, account.BlockedAt);
    }

    // ── renaming ─────────────────────────────────────────────────────────────

    [Fact]
    public void Renaming_changes_the_display_name_and_nothing_else()
    {
        var account = User(displayName: "Before");

        account.Rename("After", Now);

        Assert.Equal("After", account.DisplayName);
        Assert.Equal("ada", account.Username);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(Now, account.UpdatedAt);
    }

    [Fact]
    public void A_blocked_account_keeps_its_block_when_it_is_renamed()
    {
        var account = Blocked("5 accepted reports");

        account.Rename("Renamed while blocked", Now);

        Assert.Equal("Renamed while blocked", account.DisplayName);
        Assert.True(account.IsBlocked);
        Assert.Equal("5 accepted reports", account.BlockedReason);
        Assert.Equal(Earlier, account.BlockedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345")] // 65 characters
    public void Renaming_to_a_display_name_outside_1_to_64_characters_is_refused(string displayName)
    {
        var account = User(displayName: "Unchanged");

        Assert.Throws<ArgumentException>(() => account.Rename(displayName, Now));

        Assert.Equal("Unchanged", account.DisplayName);
        Assert.Equal(Earlier, account.UpdatedAt);
    }
}
