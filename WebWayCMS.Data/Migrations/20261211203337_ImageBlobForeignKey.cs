using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebWayCMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class ImageBlobForeignKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Every image save checks that its blob is cataloged, so no image version should name a missing
            // blob; if one does, stop here with the hashes instead of failing on the constraint. Re-uploading
            // a missing file re-catalogs it under the same hash.
            migrationBuilder.Sql(@"
DO $$
DECLARE orphans text;
BEGIN
    SELECT string_agg(DISTINCT i.""BlobHash"", ', ') INTO orphans
    FROM ""Images"" i
    WHERE NOT EXISTS (SELECT 1 FROM ""MediaBlobs"" b WHERE b.""Hash"" = i.""BlobHash"");
    IF orphans IS NOT NULL THEN
        RAISE EXCEPTION 'Cannot add FK_Images_MediaBlobs_BlobHash: image versions reference media blobs missing from the catalog: %. Re-upload those files (or delete those image versions) and restart.', orphans;
    END IF;
END $$;");

            migrationBuilder.AlterColumn<string>(
                name: "BlobHash",
                table: "Images",
                type: "character(64)",
                fixedLength: true,
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AddForeignKey(
                name: "FK_Images_MediaBlobs_BlobHash",
                table: "Images",
                column: "BlobHash",
                principalTable: "MediaBlobs",
                principalColumn: "Hash",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Images_MediaBlobs_BlobHash",
                table: "Images");

            migrationBuilder.AlterColumn<string>(
                name: "BlobHash",
                table: "Images",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character(64)",
                oldFixedLength: true,
                oldMaxLength: 64);
        }
    }
}
