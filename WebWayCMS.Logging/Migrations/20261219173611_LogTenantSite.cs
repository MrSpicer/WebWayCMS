using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Logging.Migrations
{
    /// <inheritdoc />
    public partial class LogTenantSite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SiteId",
                table: "LogEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "LogEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LogEntries_TenantId_SiteId_TimestampUtc",
                table: "LogEntries",
                columns: new[] { "TenantId", "SiteId", "TimestampUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LogEntries_TenantId_SiteId_TimestampUtc",
                table: "LogEntries");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "LogEntries");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "LogEntries");
        }
    }
}
