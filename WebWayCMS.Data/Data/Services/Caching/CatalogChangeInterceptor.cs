using System.Runtime.CompilerServices;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Caching;

/// <summary>
/// Moves the catalog's stamp after a save of <c>CatalogDbContext</c> that changed a tenant, site, host name, language or
/// setting, so every host sharing the catalog reads them again within one poll. The Data Protection keys, which that
/// context also holds, change nothing a host caches here.
/// </summary>
public sealed class CatalogChangeInterceptor : SaveChangesInterceptor
{
    private static readonly ConditionalWeakTable<DbContext, object> Pending = new();

    private readonly ICatalogGenerationStore _store;
    private readonly ICmsCacheGeneration _generation;

    public CatalogChangeInterceptor(ICatalogGenerationStore store, ICmsCacheGeneration generation)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _generation = generation ?? throw new ArgumentNullException(nameof(generation));
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Detect(eventData.Context!);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(SavingChanges(eventData, result));

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        FlushAsync(eventData.Context!).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await FlushAsync(eventData.Context!);
        return result;
    }

    private static void Detect(DbContext context)
    {
        // A save that failed leaves its mark: replaced here by what this one changes.
        Pending.Remove(context);
        if (context.ChangeTracker.Entries().Any(e =>
                e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && e.Entity is TenantDTO or SiteDTO or SiteHostnameDTO or SiteCultureDTO or SiteSettingDTO or PermissionRuleDTO))
            Pending.Add(context, context);
    }

    private async Task FlushAsync(DbContext context)
    {
        if (!Pending.Remove(context))
            return;
        // Not cancelled with the request: the change is saved, and the other hosts must hear of it.
        var (success, value, _) = await _store.BumpAsync(CancellationToken.None);
        _generation.AdvanceCatalog(success ? value : null);
    }
}
