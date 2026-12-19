using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations.Catalog
{
    /// <inheritdoc />
    public partial class Tenants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Tenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    ConnectionString = table.Column<string>(type: "text", nullable: true),
                    State = table.Column<int>(type: "integer", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenants", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_Tenants_Default",
                table: "Tenants",
                column: "IsDefault",
                unique: true,
                filter: "\"IsDefault\"");
            // Existing installations become "catalog + default tenant": only when Sites already has rows, so a fresh
            // database (whose Sites table is created afterwards by the kernel stream) gets its default tenant at boot.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF to_regclass('"Sites"') IS NOT NULL THEN
                        EXECUTE 'INSERT INTO "Tenants" ("Id", "Name", "IsDefault", "ConnectionString", "State", "CreatedUtc") '
                            || 'SELECT ''10000000-0000-4000-8000-000000000001'', ''Default tenant'', TRUE, NULL, 0, NOW() '
                            || 'WHERE EXISTS (SELECT 1 FROM "Sites") AND NOT EXISTS (SELECT 1 FROM "Tenants")';
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Tenants");
        }
    }
}
