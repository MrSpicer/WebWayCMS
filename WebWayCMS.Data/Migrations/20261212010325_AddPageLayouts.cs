using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPageLayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DefaultPageLayoutNodeId",
                table: "Sites",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PageLayouts",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ViewName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageLayouts", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_PageLayouts_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sites_DefaultPageLayoutNodeId",
                table: "Sites",
                column: "DefaultPageLayoutNodeId");

            migrationBuilder.AddForeignKey(
                name: "FK_Sites_ContentNodes_DefaultPageLayoutNodeId",
                table: "Sites",
                column: "DefaultPageLayoutNodeId",
                principalTable: "ContentNodes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sites_ContentNodes_DefaultPageLayoutNodeId",
                table: "Sites");

            migrationBuilder.DropTable(
                name: "PageLayouts");

            migrationBuilder.DropIndex(
                name: "IX_Sites_DefaultPageLayoutNodeId",
                table: "Sites");

            migrationBuilder.DropColumn(
                name: "DefaultPageLayoutNodeId",
                table: "Sites");
        }
    }
}
