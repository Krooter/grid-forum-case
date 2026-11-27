using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Users.Domain;

namespace Users.Infrastructure.Configurations;

/// <summary>The <c>users</c> table (spec/features/01-accounts.md §1). The checks repeat the entity's rules, so a row that breaks one can't be stored by any path.</summary>
public sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public const string UsernameIndex = "ux_users_username";

    public void Configure(EntityTypeBuilder<Account> account)
    {
        account.ToTable("users", table =>
        {
            table.HasCheckConstraint("ck_users_username", "username ~ '^[a-z0-9_-]{3,32}$'");
            table.HasCheckConstraint("ck_users_display_name_length", "char_length(display_name) BETWEEN 1 AND 64");
            table.HasCheckConstraint("ck_users_password_iterations", "password_iterations > 0");
            table.HasCheckConstraint("ck_users_role", "role IN ('user', 'support')");
            table.HasCheckConstraint("ck_users_status", "status IN ('Active', 'Blocked')");
            // A blocked account has its reason and time; an active one has neither (01 §1).
            table.HasCheckConstraint(
                "ck_users_block",
                "(status = 'Blocked' AND blocked_reason IS NOT NULL AND blocked_at IS NOT NULL) OR (status = 'Active' AND blocked_reason IS NULL AND blocked_at IS NULL)");
            // Reports can't block support staff (01 §5).
            table.HasCheckConstraint("ck_users_support_not_blocked", "role <> 'support' OR status = 'Active'");
        });
        account.HasKey(a => a.Id);
        account.Property(a => a.Id).ValueGeneratedNever();
        account.Property(a => a.Status).HasConversion<string>();
        account.Ignore(a => a.Password);
        account.Ignore(a => a.IsSupport);
        account.Ignore(a => a.IsBlocked);

        // 01 §1: the username is unique. The index, not the service, refuses the second registration,
        // so two requests at the same moment can't both get the name (C-05).
        account.HasIndex(a => a.Username).IsUnique().HasDatabaseName(UsernameIndex);
    }
}
