using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace WebWayCMS.Data.Migrations.Kernel
{
    /// <inheritdoc />
    public partial class Baseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CacheGenerations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CacheGenerations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ChangeSets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    RootNodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChangeSets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentSeedRecords",
                columns: table => new
                {
                    SeedId = table.Column<Guid>(type: "uuid", nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: ""),
                    Segment = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, defaultValue: ""),
                    ContentTypeKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    NodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Source = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    AppliedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentSeedRecords", x => new { x.SeedId, x.Culture, x.Segment });
                });

            migrationBuilder.CreateTable(
                name: "DataProtectionKeys",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FriendlyName = table.Column<string>(type: "text", nullable: true),
                    Xml = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataProtectionKeys", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FormComponentRegistrations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ComponentName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ViewComponentName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IconClass = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    DataTypeNamesJson = table.Column<string>(type: "text", nullable: false),
                    EditorTypeAlias = table.Column<string>(type: "text", nullable: true),
                    IsDefaultForType = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormComponentRegistrations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CMSRoutes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Pattern = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    NavigationName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    DefaultsJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    ConstraintsJson = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    DataTokensJson = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    OwningContentNodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OwningContentType = table.Column<string>(type: "text", nullable: true),
                    RouteNodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsReserved = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CMSRoutes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentNodes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentTypeKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false),
                    IsHidden = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentNodes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContentVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Segment = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    IsCurrentDraft = table.Column<bool>(type: "boolean", nullable: false),
                    Title = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    Slug = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PublishedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PublishStartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PublishEndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ChangeNote = table.Column<string>(type: "text", nullable: true),
                    ChangeSetId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomFields = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentVersions_ContentNodes_NodeId",
                        column: x => x.NodeId,
                        principalTable: "ContentNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DefaultPageLayoutNodeId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sites_ContentNodes_DefaultPageLayoutNodeId",
                        column: x => x.DefaultPageLayoutNodeId,
                        principalTable: "ContentNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContentRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Qualifier = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentRelations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentRelations_ContentVersions_SourceVersionId",
                        column: x => x.SourceVersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContentTypeRegistrations",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentTypeKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ClrTypeName = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    PluralDisplayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Category = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IconClass = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentTypeRegistrations", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_ContentTypeRegistrations_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContentZoneItems",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ComponentName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ComponentPropertiesJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    MetadataJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentZoneItems", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_ContentZoneItems_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ContentZones",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentZones", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_ContentZones_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PageControllerRegistrations",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ControllerName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ControllerTypeName = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IconClass = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    ConfigurationTypeName = table.Column<string>(type: "text", nullable: true),
                    PropertyDefinitionsJson = table.Column<string>(type: "text", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageControllerRegistrations", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_PageControllerRegistrations_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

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

            migrationBuilder.CreateTable(
                name: "Pages",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ControllerName = table.Column<string>(type: "text", nullable: false),
                    ViewName = table.Column<string>(type: "text", nullable: true),
                    ConfigurationJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pages", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_Pages_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Routes",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    Pattern = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    NavigationName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Routes", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_Routes_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WidgetRegistrations",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ComponentName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IconClass = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    ConfigurationTypeName = table.Column<string>(type: "text", nullable: true),
                    PropertyDefinitionsJson = table.Column<string>(type: "text", nullable: false),
                    SupportsList = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WidgetRegistrations", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_WidgetRegistrations_ContentVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "ContentVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SiteCultures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Culture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    IsPublic = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    Order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteCultures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SiteCultures_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SiteHostnames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Hostname = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    IsPrimary = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteHostnames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SiteHostnames_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChangeSets_RootNodeId",
                table: "ChangeSets",
                column: "RootNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_Culture_Pattern",
                table: "CMSRoutes",
                columns: new[] { "Culture", "Pattern" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_OwningContentNodeId",
                table: "CMSRoutes",
                column: "OwningContentNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_RouteNodeId",
                table: "CMSRoutes",
                column: "RouteNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CMSRoutes_SiteId",
                table: "CMSRoutes",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentNodes_SiteId",
                table: "ContentNodes",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentRelations_SourceVersionId_Name",
                table: "ContentRelations",
                columns: new[] { "SourceVersionId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentRelations_TargetNodeId_Name",
                table: "ContentRelations",
                columns: new[] { "TargetNodeId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentSeedRecords_NodeId",
                table: "ContentSeedRecords",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentTypeRegistrations_Category",
                table: "ContentTypeRegistrations",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_ContentTypeRegistrations_ContentTypeKey",
                table: "ContentTypeRegistrations",
                column: "ContentTypeKey");

            migrationBuilder.CreateIndex(
                name: "IX_ContentVersions_ChangeSetId",
                table: "ContentVersions",
                column: "ChangeSetId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentVersions_PublishEndUtc",
                table: "ContentVersions",
                column: "PublishEndUtc",
                filter: "\"PublishEndUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ContentVersions_PublishStartUtc",
                table: "ContentVersions",
                column: "PublishStartUtc",
                filter: "\"PublishStartUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ContentVersions_Slug",
                table: "ContentVersions",
                column: "Slug");

            migrationBuilder.CreateIndex(
                name: "UX_ContentVersion_DraftVariant",
                table: "ContentVersions",
                columns: new[] { "NodeId", "Culture", "Segment", "IsCurrentDraft" },
                unique: true,
                filter: "\"IsCurrentDraft\"");

            migrationBuilder.CreateIndex(
                name: "UX_ContentVersion_Number",
                table: "ContentVersions",
                columns: new[] { "NodeId", "Culture", "Segment", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ContentVersion_PublishedVariant",
                table: "ContentVersions",
                columns: new[] { "NodeId", "Culture", "Segment" },
                unique: true,
                filter: "\"State\" = 3");

            migrationBuilder.CreateIndex(
                name: "IX_FormComponentRegistrations_Category",
                table: "FormComponentRegistrations",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_FormComponentRegistrations_ComponentName",
                table: "FormComponentRegistrations",
                column: "ComponentName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormComponentRegistrations_IsActive",
                table: "FormComponentRegistrations",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_PageControllerRegistrations_Category",
                table: "PageControllerRegistrations",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_PageControllerRegistrations_ControllerName",
                table: "PageControllerRegistrations",
                column: "ControllerName");

            migrationBuilder.CreateIndex(
                name: "IX_PageControllerRegistrations_IsActive",
                table: "PageControllerRegistrations",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "UX_SiteCultures_Default",
                table: "SiteCultures",
                column: "SiteId",
                unique: true,
                filter: "\"IsDefault\"");

            migrationBuilder.CreateIndex(
                name: "UX_SiteCultures_Site_Culture",
                table: "SiteCultures",
                columns: new[] { "SiteId", "Culture" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SiteHostnames_Hostname",
                table: "SiteHostnames",
                column: "Hostname",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SiteHostnames_SiteId",
                table: "SiteHostnames",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_Sites_DefaultPageLayoutNodeId",
                table: "Sites",
                column: "DefaultPageLayoutNodeId");

            migrationBuilder.CreateIndex(
                name: "UX_Sites_Default",
                table: "Sites",
                column: "IsDefault",
                unique: true,
                filter: "\"IsDefault\"");

            migrationBuilder.CreateIndex(
                name: "IX_WidgetRegistrations_Category",
                table: "WidgetRegistrations",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_WidgetRegistrations_ComponentName",
                table: "WidgetRegistrations",
                column: "ComponentName");

            migrationBuilder.CreateIndex(
                name: "IX_WidgetRegistrations_IsActive",
                table: "WidgetRegistrations",
                column: "IsActive");

            migrationBuilder.AddForeignKey(
                name: "FK_CMSRoutes_Sites_SiteId",
                table: "CMSRoutes",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ContentNodes_Sites_SiteId",
                table: "ContentNodes",
                column: "SiteId",
                principalTable: "Sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ContentNodes_Sites_SiteId",
                table: "ContentNodes");

            migrationBuilder.DropTable(
                name: "CacheGenerations");

            migrationBuilder.DropTable(
                name: "ChangeSets");

            migrationBuilder.DropTable(
                name: "CMSRoutes");

            migrationBuilder.DropTable(
                name: "ContentRelations");

            migrationBuilder.DropTable(
                name: "ContentSeedRecords");

            migrationBuilder.DropTable(
                name: "ContentTypeRegistrations");

            migrationBuilder.DropTable(
                name: "ContentZoneItems");

            migrationBuilder.DropTable(
                name: "ContentZones");

            migrationBuilder.DropTable(
                name: "DataProtectionKeys");

            migrationBuilder.DropTable(
                name: "FormComponentRegistrations");

            migrationBuilder.DropTable(
                name: "PageControllerRegistrations");

            migrationBuilder.DropTable(
                name: "PageLayouts");

            migrationBuilder.DropTable(
                name: "Pages");

            migrationBuilder.DropTable(
                name: "Routes");

            migrationBuilder.DropTable(
                name: "SiteCultures");

            migrationBuilder.DropTable(
                name: "SiteHostnames");

            migrationBuilder.DropTable(
                name: "WidgetRegistrations");

            migrationBuilder.DropTable(
                name: "ContentVersions");

            migrationBuilder.DropTable(
                name: "Sites");

            migrationBuilder.DropTable(
                name: "ContentNodes");
        }
    }
}
