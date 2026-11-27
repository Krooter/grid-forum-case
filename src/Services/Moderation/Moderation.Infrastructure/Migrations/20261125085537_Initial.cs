using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Moderation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "assessments",
                columns: table => new
                {
                    report_id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_violation = table.Column<bool>(type: "boolean", nullable: false),
                    rule_code = table.Column<string>(type: "text", nullable: true),
                    rationale = table.Column<string>(type: "text", nullable: false),
                    assessor = table.Column<string>(type: "text", nullable: false),
                    assessed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assessments", x => x.report_id);
                    table.CheckConstraint("ck_assessments_assessor", "assessor IN ('claude', 'keywords')");
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => x.message_id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    seq = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.seq);
                });

            migrationBuilder.CreateTable(
                name: "rules",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false, collation: "C"),
                    title = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    keywords = table.Column<string[]>(type: "text[]", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rules", x => x.code);
                    table.CheckConstraint("ck_rules_code_length", "char_length(code) BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_rules_description_length", "char_length(description) BETWEEN 1 AND 2000");
                    table.CheckConstraint("ck_rules_title_length", "char_length(title) BETWEEN 1 AND 200");
                });

            migrationBuilder.InsertData(
                table: "rules",
                columns: new[] { "code", "active", "created_at", "description", "keywords", "title", "updated_at" },
                values: new object[,]
                {
                    { "R1-harassment", true, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "Insults, personal attacks or hateful language aimed at a person or a group. Criticising an idea or a piece of work is allowed.", new[] { "idiot", "moron", "loser", "shut up", "i hate you" }, "No harassment or hate speech", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "R2-spam", true, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "Unsolicited promotion, scams, or the same message posted repeatedly.", new[] { "buy now", "free money", "click here", "limited offer", "promo code" }, "No spam or advertising", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "R3-personal-data", true, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "Someone else's address, phone number, documents or other private details, posted without their consent.", new[] { "home address", "phone number is", "passport number" }, "No personal data of other people", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "R4-threats", true, new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), "Threatening a person or a group, or encouraging others to harm them.", new[] { "kill you", "i will hurt", "i'll find you", "burn down" }, "No threats or calls for violence", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.CreateIndex(
                name: "ix_assessments_assessed_at",
                table: "assessments",
                column: "assessed_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_message_id",
                table: "outbox_messages",
                column: "message_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_unpublished",
                table: "outbox_messages",
                column: "seq",
                filter: "published_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "assessments");

            migrationBuilder.DropTable(
                name: "inbox_messages");

            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropTable(
                name: "rules");
        }
    }
}
