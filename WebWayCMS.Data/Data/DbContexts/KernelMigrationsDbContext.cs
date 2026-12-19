using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the kernel's tables. Migrations only: code uses <see cref="CmsDbContext"/>.</summary>
public sealed class KernelMigrationsDbContext : CmsExtensionDbContext<KernelMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_Kernel";

    private static readonly HashSet<Type> ModuleEntities =
    [
        typeof(ImageDTO),
        typeof(MediaBlobDTO),
        typeof(MediaBlobBytesDTO),
        typeof(ArticleDTO),
        typeof(ArticleListDTO),
        typeof(ContentBlockDTO),
        typeof(PageSetSnapshot),
        typeof(PageSetSnapshotItem),
        typeof(EditorPresenceDTO),
        typeof(ContentActivityDTO),
    ];

    public KernelMigrationsDbContext(DbContextOptions<KernelMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType) => (entityType.Assembly == typeof(CmsDbContext).Assembly || entityType == typeof(DataProtectionKey))
        && !ModuleEntities.Contains(entityType);
}
