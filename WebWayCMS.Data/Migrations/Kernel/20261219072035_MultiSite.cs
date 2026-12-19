using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations.Kernel
{
    /// <inheritdoc />
    public partial class MultiSite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords");

            migrationBuilder.DropIndex(
                name: "IX_CMSRoutes_Culture_Pattern",
                table: "CMSRoutes");

            migrationBuilder.DropIndex(
                name: "IX_CMSRoutes_SiteId",
                table: "CMSRoutes");

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "SiteHostnames",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "SiteId",
                table: "ContentSeedRecords",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Until now every seed item was applied to the default site.
            migrationBuilder.Sql(
                """
                UPDATE "ContentSeedRecords"
                SET "SiteId" = (SELECT "Id" FROM "Sites" WHERE "IsDefault" ORDER BY "Id" LIMIT 1)
                WHERE EXISTS (SELECT 1 FROM "Sites" WHERE "IsDefault");
                """);

            migrationBuilder.AddPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords",
                columns: new[] { "SiteId", "SeedId", "Culture", "Segment" });

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_SiteId_Culture_Pattern",
                table: "CMSRoutes",
                columns: new[] { "SiteId", "Culture", "Pattern" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords");

            migrationBuilder.DropIndex(
                name: "IX_CMSRoutes_SiteId_Culture_Pattern",
                table: "CMSRoutes");

            // The old key has no room for another site's rows. Routes that repeat a pattern on another site stop the
            // step below instead: they are live URLs, so remove that site's routes by hand first.
            migrationBuilder.Sql(
                """
                DELETE FROM "ContentSeedRecords"
                WHERE "SiteId" NOT IN (SELECT "Id" FROM "Sites" WHERE "IsDefault");
                """);

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "SiteHostnames");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "ContentSeedRecords");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ContentSeedRecords",
                table: "ContentSeedRecords",
                columns: new[] { "SeedId", "Culture", "Segment" });

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_Culture_Pattern",
                table: "CMSRoutes",
                columns: new[] { "Culture", "Pattern" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_SiteId",
                table: "CMSRoutes",
                column: "SiteId");
        }
    }
}
