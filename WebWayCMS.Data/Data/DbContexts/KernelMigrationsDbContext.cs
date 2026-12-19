using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the kernel's tables. Migrations only: code uses <see cref="CmsDbContext"/>.</summary>
public sealed class KernelMigrationsDbContext : CmsExtensionDbContext<KernelMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_Kernel";

    public KernelMigrationsDbContext(DbContextOptions<KernelMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType)
        => base.Owns(entityType) || entityType == typeof(DataProtectionKey);
}
