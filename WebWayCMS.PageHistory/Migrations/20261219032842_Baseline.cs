using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations.PageHistory
{
    /// <inheritdoc />
    public partial class Baseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PageSetSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PageNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    PageVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Segment = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StateHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ChangeSetId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageSetSnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PageSetSnapshotItems",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ZoneNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageSetSnapshotItems", x => new { x.SnapshotId, x.ItemVersionId });
                    table.ForeignKey(
                        name: "FK_PageSetSnapshotItems_PageSetSnapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "PageSetSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshotItems_ItemNodeId",
                table: "PageSetSnapshotItems",
                column: "ItemNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshotItems_ItemVersionId",
                table: "PageSetSnapshotItems",
                column: "ItemVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshotItems_ZoneNodeId",
                table: "PageSetSnapshotItems",
                column: "ZoneNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Culture_Segment_CreatedUtc",
                table: "PageSetSnapshots",
                columns: new[] { "PageNodeId", "Culture", "Segment", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshots_PageNodeId_Culture_Segment_Kind_CreatedUtc",
                table: "PageSetSnapshots",
                columns: new[] { "PageNodeId", "Culture", "Segment", "Kind", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PageSetSnapshots_PageVersionId",
                table: "PageSetSnapshots",
                column: "PageVersionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PageSetSnapshotItems");

            migrationBuilder.DropTable(
                name: "PageSetSnapshots");
        }
    }
}
