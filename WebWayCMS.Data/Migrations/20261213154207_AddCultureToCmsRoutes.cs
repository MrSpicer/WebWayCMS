using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCultureToCmsRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CMSRoutes_Pattern",
                table: "CMSRoutes");

            migrationBuilder.AddColumn<string>(
                name: "Culture",
                table: "CMSRoutes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_Culture_Pattern",
                table: "CMSRoutes",
                columns: new[] { "Culture", "Pattern" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CMSRoutes_Culture_Pattern",
                table: "CMSRoutes");

            migrationBuilder.DropColumn(
                name: "Culture",
                table: "CMSRoutes");

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_Pattern",
                table: "CMSRoutes",
                column: "Pattern",
                unique: true);
        }
    }
}
