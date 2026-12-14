using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVariantToContentSeedRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords");

            migrationBuilder.AddColumn<string>(
                name: "Culture",
                table: "ContentSeedRecords",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Segment",
                table: "ContentSeedRecords",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords",
                columns: new[] { "SeedId", "Culture", "Segment" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords");

            migrationBuilder.DropColumn(
                name: "Culture",
                table: "ContentSeedRecords");

            migrationBuilder.DropColumn(
                name: "Segment",
                table: "ContentSeedRecords");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords",
                column: "SeedId");
        }
    }
}
