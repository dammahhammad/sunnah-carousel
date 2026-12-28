using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sunnah.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "carousel_drafts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scheduled_for = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    hadith_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    style = table.Column<string>(type: "jsonb", nullable: false),
                    caption = table.Column<string>(type: "character varying(2200)", maxLength: 2200, nullable: true),
                    approval_message_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    publish_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    external_post_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    failure_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    hadith_narrator = table.Column<string>(type: "text", nullable: false),
                    hadith_text = table.Column<string>(type: "text", nullable: false),
                    hadith_book_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    hadith_collection = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    hadith_collection_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    hadith_grade = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    hadith_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    hadith_source_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_carousel_drafts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbound_messages",
                columns: table => new
                {
                    provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    provider_message_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    draft_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbound_messages", x => new { x.provider, x.provider_message_id });
                });

            migrationBuilder.CreateTable(
                name: "revision_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    feedback = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    draft_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revision_requests", x => x.id);
                    table.ForeignKey(
                        name: "fk_revision_requests_carousel_drafts_draft_id",
                        column: x => x.draft_id,
                        principalTable: "carousel_drafts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "slides",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    index = table.Column<int>(type: "integer", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    scene_prompt = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    alt_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    user_tags = table.Column<string>(type: "jsonb", nullable: false),
                    background_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    rendered_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    draft_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    footnote = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    headline = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_slides", x => x.id);
                    table.ForeignKey(
                        name: "fk_slides_carousel_drafts_draft_id",
                        column: x => x.draft_id,
                        principalTable: "carousel_drafts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_carousel_drafts_approval_message_id",
                table: "carousel_drafts",
                column: "approval_message_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_carousel_drafts_external_post_id",
                table: "carousel_drafts",
                column: "external_post_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_carousel_drafts_hadith_key",
                table: "carousel_drafts",
                column: "hadith_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_carousel_drafts_scheduled_for",
                table: "carousel_drafts",
                column: "scheduled_for",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_carousel_drafts_status_updated_at",
                table: "carousel_drafts",
                columns: new[] { "status", "updated_at" },
                filter: "status IN ('Drafting', 'GeneratingAssets', 'RevisionRequested', 'Approved', 'Publishing', 'PendingApproval')");

            migrationBuilder.CreateIndex(
                name: "ix_inbound_messages_draft_id",
                table: "inbound_messages",
                column: "draft_id");

            migrationBuilder.CreateIndex(
                name: "ix_revision_requests_draft_id",
                table: "revision_requests",
                column: "draft_id");

            migrationBuilder.CreateIndex(
                name: "ix_slides_draft_id_index",
                table: "slides",
                columns: new[] { "draft_id", "index" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inbound_messages");

            migrationBuilder.DropTable(
                name: "revision_requests");

            migrationBuilder.DropTable(
                name: "slides");

            migrationBuilder.DropTable(
                name: "carousel_drafts");
        }
    }
}
