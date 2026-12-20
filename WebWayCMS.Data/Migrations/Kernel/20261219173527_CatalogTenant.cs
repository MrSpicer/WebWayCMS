using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations.Kernel
{
    /// <inheritdoc />
    public partial class CatalogTenant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Sites",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "SiteSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Scope = table.Column<int>(type: "integer", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Value = table.Column<string>(type: "text", nullable: false),
                    IsSecret = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SiteSettings_Scope_ScopeId_Key",
                table: "SiteSettings",
                columns: new[] { "Scope", "ScopeId", "Key" },
                unique: true);
            // Existing sites belong to the default tenant the catalog migration just created. A tenant's own database has no
            // Tenants table, so the statement is built only where there is one: PostgreSQL resolves its tables up front.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF to_regclass('"Tenants"') IS NOT NULL THEN
                        EXECUTE 'UPDATE "Sites" SET "TenantId" = COALESCE('
                            || '(SELECT "Id" FROM "Tenants" WHERE "IsDefault" LIMIT 1), ''10000000-0000-4000-8000-000000000001'') '
                            || 'WHERE "TenantId" = ''00000000-0000-0000-0000-000000000000''';
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Sites");
        }
    }
}
