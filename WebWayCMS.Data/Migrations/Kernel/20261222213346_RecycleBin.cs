using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations.Kernel
{
    /// <inheritdoc />
    public partial class RecycleBin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RecycleBinEntryId",
                table: "ContentVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RecycleBinEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: true),
                    NodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentTypeKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Segment = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DeletedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecycleBinEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecycleBinEntryNodes",
                columns: table => new
                {
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    NodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Depth = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecycleBinEntryNodes", x => new { x.EntryId, x.NodeId });
                    table.ForeignKey(
                        name: "FK_RecycleBinEntryNodes_ContentNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "ContentNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RecycleBinEntryNodes_RecycleBinEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "RecycleBinEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContentVersions_RecycleBinEntryId",
                table: "ContentVersions",
                column: "RecycleBinEntryId",
                filter: "\"RecycleBinEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RecycleBinEntries_NodeId",
                table: "RecycleBinEntries",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_RecycleBinEntries_SiteId_DeletedUtc",
                table: "RecycleBinEntries",
                columns: new[] { "SiteId", "DeletedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_RecycleBinEntryNodes_NodeId",
                table: "RecycleBinEntryNodes",
                column: "NodeId");

            migrationBuilder.AddForeignKey(
                name: "FK_ContentVersions_RecycleBinEntries_RecycleBinEntryId",
                table: "ContentVersions",
                column: "RecycleBinEntryId",
                principalTable: "RecycleBinEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ContentVersions_RecycleBinEntries_RecycleBinEntryId",
                table: "ContentVersions");

            migrationBuilder.DropTable(
                name: "RecycleBinEntryNodes");

            migrationBuilder.DropTable(
                name: "RecycleBinEntries");

            migrationBuilder.DropIndex(
                name: "IX_ContentVersions_RecycleBinEntryId",
                table: "ContentVersions");

            migrationBuilder.DropColumn(
                name: "RecycleBinEntryId",
                table: "ContentVersions");
        }
    }
}
