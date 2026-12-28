using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Accounts.Migrations
{
    /// <inheritdoc />
    public partial class UniqueSystemGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Two saves at the same moment could store a grant twice; which row stays makes no difference.
            migrationBuilder.Sql(
                """
                DELETE FROM "SiteGrants" a USING "SiteGrants" b
                WHERE a."ScopeId" IS NULL AND b."ScopeId" IS NULL AND a."UserId" = b."UserId"
                  AND a."RoleName" = b."RoleName" AND a."Scope" = b."Scope" AND a."Id" > b."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_SiteGrants_UserId_RoleName_Scope",
                table: "SiteGrants",
                columns: new[] { "UserId", "RoleName", "Scope" },
                unique: true,
                filter: "\"ScopeId\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SiteGrants_UserId_RoleName_Scope",
                table: "SiteGrants");
        }
    }
}
