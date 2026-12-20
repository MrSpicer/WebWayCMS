using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Accounts.Migrations
{
    /// <inheritdoc />
    public partial class SiteAdminMemberships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // An Admin membership means system Admin. SiteGrants gave every Admin of the time a system grant, so one without it
            // is a site's Admin, whose membership reached further than their grant.
            migrationBuilder.Sql(
                """
                DELETE FROM "AspNetUserRoles"
                WHERE "RoleId" IN (SELECT "Id" FROM "AspNetRoles" WHERE "NormalizedName" = 'ADMIN')
                  AND "UserId" NOT IN (SELECT "UserId" FROM "SiteGrants" WHERE "Scope" = 0 AND "RoleName" = 'Admin');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the removed memberships gave access nobody had granted.
        }
    }
}
