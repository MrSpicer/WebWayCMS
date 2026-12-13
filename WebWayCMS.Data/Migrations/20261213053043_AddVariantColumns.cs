using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVariantColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PageSetSnapshots_PageNodeId_CreatedUtc",
                table: "PageSetSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Kind_CreatedUtc",
                table: "PageSetSnapshots");

            migrationBuilder.AddColumn<string>(
                name: "Culture",
                table: "PageSetSnapshots",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Segment",
                table: "PageSetSnapshots",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Culture",
                table: "EditorPresence",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Segment",
                table: "EditorPresence",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Culture",
                table: "ContentActivity",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Segment",
                table: "ContentActivity",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Culture_Segment_CreatedUtc",
                table: "PageSetSnapshots",
                columns: new[] { "PageNodeId", "Culture", "Segment", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Culture_Segment_Kind_CreatedUtc",
                table: "PageSetSnapshots",
                columns: new[] { "PageNodeId", "Culture", "Segment", "Kind", "CreatedUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Culture_Segment_CreatedUtc",
                table: "PageSetSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Culture_Segment_Kind_CreatedUtc",
                table: "PageSetSnapshots");

            migrationBuilder.DropColumn(
                name: "Culture",
                table: "PageSetSnapshots");

            migrationBuilder.DropColumn(
                name: "Segment",
                table: "PageSetSnapshots");

            migrationBuilder.DropColumn(
                name: "Culture",
                table: "EditorPresence");

            migrationBuilder.DropColumn(
                name: "Segment",
                table: "EditorPresence");

            migrationBuilder.DropColumn(
                name: "Culture",
                table: "ContentActivity");

            migrationBuilder.DropColumn(
                name: "Segment",
                table: "ContentActivity");

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshots_PageNodeId_CreatedUtc",
                table: "PageSetSnapshots",
                columns: new[] { "PageNodeId", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Kind_CreatedUtc",
                table: "PageSetSnapshots",
                columns: new[] { "PageNodeId", "Kind", "CreatedUtc" });
        }
    }
}
