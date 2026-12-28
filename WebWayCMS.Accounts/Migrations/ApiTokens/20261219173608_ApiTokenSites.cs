using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Mcp.Migrations
{
    /// <inheritdoc />
    public partial class ApiTokenSites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ApiTokenSites",
                columns: table => new
                {
                    TokenId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiTokenSites", x => new { x.TokenId, x.SiteId });
                    table.ForeignKey(
                        name: "FK_ApiTokenSites_ApiTokens_TokenId",
                        column: x => x.TokenId,
                        principalTable: "ApiTokens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApiTokenSites");
        }
    }
}
