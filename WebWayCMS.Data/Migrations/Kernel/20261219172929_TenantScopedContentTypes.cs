using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations.Kernel
{
    /// <inheritdoc />
    public partial class TenantScopedContentTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "SiteId",
                table: "ContentNodes",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.Sql("""
                UPDATE "ContentNodes"
                SET "SiteId" = NULL
                WHERE "ContentTypeKey" IN ('images', 'contenttypes', 'widgets', 'pagetypes');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "ContentNodes"
                SET "SiteId" = COALESCE(
                    (SELECT "Id" FROM "Sites" WHERE "IsDefault" LIMIT 1),
                    (SELECT "Id" FROM "Sites" ORDER BY "CreatedUtc" LIMIT 1))
                WHERE "SiteId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "SiteId",
                table: "ContentNodes",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
