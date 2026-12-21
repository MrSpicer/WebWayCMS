using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Caching;

/// <inheritdoc cref="ICatalogGenerationStore"/>
/// <remarks>It always works on the main database, whichever tenant's request changed the catalog.</remarks>
public class CatalogGenerationStore : CacheGenerationStore, ICatalogGenerationStore
{
    internal const int CatalogRowId = 2;

    public CatalogGenerationStore(IServiceScopeFactory scopeFactory) : base(scopeFactory)
    {
    }

    protected override int RowId => CatalogRowId;

    public override async Task<long> ReadAsync(CancellationToken ct = default)
    {
        using var main = TenantOverrideScope.Use(TenantDefaults.DefaultTenantId);
        return await base.ReadAsync(ct);
    }

    public override async Task<(bool Success, long? Value, string? ErrorMessage)> BumpAsync(CancellationToken ct = default)
    {
        using var main = TenantOverrideScope.Use(TenantDefaults.DefaultTenantId);
        return await base.BumpAsync(ct);
    }
}
