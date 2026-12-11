using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sites", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SiteHostnames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Hostname = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    IsPrimary = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteHostnames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SiteHostnames_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SiteHostnames_Hostname",
                table: "SiteHostnames",
                column: "Hostname",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SiteHostnames_SiteId",
                table: "SiteHostnames",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "UX_Sites_Default",
                table: "Sites",
                column: "IsDefault",
                unique: true,
                filter: "\"IsDefault\"");

            // Nullable first, so existing rows can be backfilled before the column is required.
            migrationBuilder.AddColumn<Guid>(
                name: "SiteId",
                table: "CMSRoutes",
                type: "uuid",
                nullable: true);

            // A database that already holds content or routes gets a default site now (a generated id: the content
            // seed's site block applies only to a database with no site yet) and every row is placed in it. A fresh
            // database gets no site here; the boot step creates it before anything writes a node or a route.
            var siteId = Guid.NewGuid();
            migrationBuilder.Sql($"""
                INSERT INTO "Sites" ("Id", "Name", "IsDefault", "CreatedUtc")
                SELECT '{siteId}', 'Default site', TRUE, now()
                WHERE EXISTS (SELECT 1 FROM "ContentNodes") OR EXISTS (SELECT 1 FROM "CMSRoutes");
                UPDATE "ContentNodes" SET "SiteId" = '{siteId}'
                WHERE "SiteId" IS NULL OR "SiteId" NOT IN (SELECT "Id" FROM "Sites");
                UPDATE "CMSRoutes" SET "SiteId" = '{siteId}'
                WHERE "SiteId" IS NULL OR "SiteId" NOT IN (SELECT "Id" FROM "Sites");
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "SiteId",
                table: "ContentNodes",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "SiteId",
                table: "CMSRoutes",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_SiteId",
                table: "CMSRoutes",
                column: "SiteId");

            migrationBuilder.AddForeignKey(
                name: "FK_CMSRoutes_Sites_SiteId",
                table: "CMSRoutes",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ContentNodes_Sites_SiteId",
                table: "ContentNodes",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CMSRoutes_Sites_SiteId",
                table: "CMSRoutes");

            migrationBuilder.DropForeignKey(
                name: "FK_ContentNodes_Sites_SiteId",
                table: "ContentNodes");

            migrationBuilder.DropTable(
                name: "SiteHostnames");

            migrationBuilder.DropTable(
                name: "Sites");

            migrationBuilder.DropIndex(
                name: "IX_CMSRoutes_SiteId",
                table: "CMSRoutes");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "CMSRoutes");

            migrationBuilder.AlterColumn<Guid>(
                name: "SiteId",
                table: "ContentNodes",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
