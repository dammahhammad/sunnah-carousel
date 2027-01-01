using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sunnah.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HadithApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_carousel_drafts_status_updated_at",
                table: "carousel_drafts");

            migrationBuilder.AddColumn<string[]>(
                name: "rejected_hadith_keys",
                table: "carousel_drafts",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.CreateIndex(
                name: "ix_carousel_drafts_status_updated_at",
                table: "carousel_drafts",
                columns: new[] { "status", "updated_at" },
                filter: "status IN ('PendingHadithApproval', 'HadithRejected', 'Drafting', 'GeneratingAssets', 'RevisionRequested', 'Approved', 'Publishing', 'PendingApproval')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_carousel_drafts_status_updated_at",
                table: "carousel_drafts");

            migrationBuilder.DropColumn(
                name: "rejected_hadith_keys",
                table: "carousel_drafts");

            migrationBuilder.CreateIndex(
                name: "ix_carousel_drafts_status_updated_at",
                table: "carousel_drafts",
                columns: new[] { "status", "updated_at" },
                filter: "status IN ('Drafting', 'GeneratingAssets', 'RevisionRequested', 'Approved', 'Publishing', 'PendingApproval')");
        }
    }
}
