using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Accounts.Migrations
{
    /// <inheritdoc />
    public partial class SiteGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SiteGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    RoleName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Scope = table.Column<int>(type: "integer", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteGrants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SiteGrants_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SiteGrants_UserId_RoleName_Scope_ScopeId",
                table: "SiteGrants",
                columns: new[] { "UserId", "RoleName", "Scope", "ScopeId" },
                unique: true);
            // Existing role memberships become grants: system Admins, and tenant-wide roles on the default tenant.
            migrationBuilder.Sql(
                """
                INSERT INTO "SiteGrants" ("Id", "UserId", "RoleName", "Scope", "ScopeId")
                SELECT gen_random_uuid(), ur."UserId", r."Name",
                       CASE WHEN r."Name" = 'Admin' THEN 0 ELSE 1 END,
                       CASE WHEN r."Name" = 'Admin' THEN NULL::uuid ELSE '10000000-0000-4000-8000-000000000001'::uuid END
                FROM "AspNetUserRoles" ur
                JOIN "AspNetRoles" r ON r."Id" = ur."RoleId"
                WHERE NOT EXISTS (SELECT 1 FROM "SiteGrants");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SiteGrants");
        }
    }
}
