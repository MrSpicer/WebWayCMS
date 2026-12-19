using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace WebWayCMS.Data.Migrations.EditingAwareness
{
    /// <inheritdoc />
    public partial class Baseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContentActivity",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    RootNodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContentTypeKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Segment = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    EditorSessionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Via = table.Column<int>(type: "integer", nullable: false),
                    OccurredUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentActivity", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EditorPresence",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    NodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    RootNodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContentTypeKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Segment = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Screen = table.Column<int>(type: "integer", nullable: false),
                    StartedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSeenUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EditorPresence", x => x.SessionId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContentActivity_NodeId_Id",
                table: "ContentActivity",
                columns: new[] { "NodeId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentActivity_OccurredUtc",
                table: "ContentActivity",
                column: "OccurredUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ContentActivity_RootNodeId_Id",
                table: "ContentActivity",
                columns: new[] { "RootNodeId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_EditorPresence_LastSeenUtc",
                table: "EditorPresence",
                column: "LastSeenUtc");

            migrationBuilder.CreateIndex(
                name: "IX_EditorPresence_NodeId",
                table: "EditorPresence",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_EditorPresence_RootNodeId",
                table: "EditorPresence",
                column: "RootNodeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContentActivity");

            migrationBuilder.DropTable(
                name: "EditorPresence");
        }
    }
}
