using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the presence and change feed tables. Migrations only: code uses <see cref="CmsDbContext"/>.</summary>
public sealed class EditingAwarenessMigrationsDbContext : CmsExtensionDbContext<EditingAwarenessMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_EditingAwareness";

    public EditingAwarenessMigrationsDbContext(DbContextOptions<EditingAwarenessMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType) => entityType == typeof(EditorPresenceDTO)
        || entityType == typeof(ContentActivityDTO);
}
