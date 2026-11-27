using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Moderation.Domain;

namespace Moderation.Infrastructure.Configurations;

public sealed class RuleConfiguration : IEntityTypeConfiguration<Rule>
{
    // The seeded rules are part of the model, so their timestamps are fixed, not the time a database was created.
    private static readonly DateTime SeededAt = new(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc);

    public void Configure(EntityTypeBuilder<Rule> rule)
    {
        rule.ToTable("rules", table =>
        {
            table.HasCheckConstraint("ck_rules_code_length", "char_length(code) BETWEEN 1 AND 64");
            table.HasCheckConstraint("ck_rules_title_length", "char_length(title) BETWEEN 1 AND 200");
            table.HasCheckConstraint("ck_rules_description_length", "char_length(description) BETWEEN 1 AND 2000");
        });

        // The primary key refuses a second rule with the same code, so two POST /rules at the same
        // moment can't both get in (C-05). The "C" collation makes "by code" the same order in the
        // database as in the keyword assessor, whatever the database's locale.
        rule.HasKey(r => r.Id);
        rule.Property(r => r.Id).HasColumnName("code").UseCollation("C");
        rule.Ignore(r => r.Code);
        rule.Property(r => r.Keywords).HasColumnType("text[]");

        // The four rules a new database starts with (05 §1). They are inserted by the migration,
        // once: what support changes afterwards stays.
        rule.HasData(
            Seed("R1-harassment", "No harassment or hate speech",
                "Insults, personal attacks or hateful language aimed at a person or a group. Criticising an idea or a piece of work is allowed.",
                "idiot", "moron", "loser", "shut up", "i hate you"),
            Seed("R2-spam", "No spam or advertising",
                "Unsolicited promotion, scams, or the same message posted repeatedly.",
                "buy now", "free money", "click here", "limited offer", "promo code"),
            Seed("R3-personal-data", "No personal data of other people",
                "Someone else's address, phone number, documents or other private details, posted without their consent.",
                "home address", "phone number is", "passport number"),
            Seed("R4-threats", "No threats or calls for violence",
                "Threatening a person or a group, or encouraging others to harm them.",
                "kill you", "i will hurt", "i'll find you", "burn down"));
    }

    private static Rule Seed(string code, string title, string description, params string[] keywords) =>
        Rule.Create(code, title, description, keywords, active: true, SeededAt)
        ?? throw new InvalidOperationException($"The seeded rule {code} isn't a valid rule.");
}
