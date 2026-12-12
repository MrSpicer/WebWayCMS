using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ContentVersions_PublishEndUtc",
                table: "ContentVersions",
                column: "PublishEndUtc",
                filter: "\"PublishEndUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ContentVersions_PublishStartUtc",
                table: "ContentVersions",
                column: "PublishStartUtc",
                filter: "\"PublishStartUtc\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ContentVersions_PublishEndUtc",
                table: "ContentVersions");

            migrationBuilder.DropIndex(
                name: "IX_ContentVersions_PublishStartUtc",
                table: "ContentVersions");
        }
    }
}
