using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Mcp.Migrations
{
    /// <inheritdoc />
    public partial class ApiTokenPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Permissions",
                table: "ApiTokens",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Permissions",
                table: "ApiTokens");
        }
    }
}
