using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>Runs boot work in its sites, each time in that site's <see cref="ISiteScope"/> and on a DI scope of its own.</summary>
internal static class CmsSiteBoot
{
    private static readonly AsyncLocal<SiteSubset?> Current = new();

    /// <summary>
    /// Narrows the boot work this flow runs to <paramref name="siteIds"/>, until it is disposed: <see cref="ForEachSite"/>
    /// runs those only and <see cref="RunWithNoSite"/>, whose work belongs to the installation, nothing.
    /// </summary>
    internal static SiteSubset Only(IReadOnlyCollection<Guid> siteIds) => Current.Value = new SiteSubset(siteIds);

    /// <summary>The sites the work is narrowed to, and how many of its steps failed.</summary>
    internal sealed class SiteSubset(IReadOnlyCollection<Guid> siteIds) : IDisposable
    {
        public IReadOnlyCollection<Guid> SiteIds { get; } = siteIds;

        public int Failures { get; set; }

        public void Dispose() => Current.Value = null;
    }

    /// <summary>
    /// Runs <paramref name="run"/> once for every site this host serves, the default one first; once with no site when none exists (the
    /// site step was skipped), where creating site content throws. A failure is handed to <paramref name="failed"/>; it
    /// stops the boot when <paramref name="throwOnError"/>, else the next site runs. Sites of a tenant that is not active
    /// are skipped, and where a failure would stop the boot, one of a non-default tenant only marks that tenant unavailable.
    /// </summary>
    internal static void ForEachSite(this IHost app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
    {
        var registry = app.Services.GetRequiredService<ISiteRegistry>();
        IReadOnlyList<Guid> siteIds = [];
        Guard(throwOnError, failed, () => siteIds = registry.SiteIds);
        if (Current.Value is { } subset)
        {
            siteIds = siteIds.Where(subset.SiteIds.Contains).ToList();
        }
        else if (siteIds.Count == 0)
        {
            app.RunWithNoSite(throwOnError, failed, run);
            return;
        }
        else
        {
            var tenancy = app.Services.GetRequiredService<IOptions<TenancyOptions>>().Value;
            Guard(throwOnError, failed, () => siteIds = registry.ServedSites(tenancy));
        }

        var sites = app.Services.GetRequiredService<ISiteScope>();
        foreach (var siteId in siteIds)
        {
            // Asked for each site: a failure of one takes the tenant's other sites out too.
            if (!registry.IsTenantActive(siteId))
                continue;

            using var site = sites.Use(siteId);
            if (throwOnError && registry.TenantOfSite(siteId) is { } tenant && tenant != TenantDefaults.DefaultTenantId)
                RunIsolated(app, tenant, failed, run);
            else
                RunInScope(app, throwOnError, failed, run);
        }
    }

    /// <summary>Runs <paramref name="run"/> once, declared to belong to no site.</summary>
    internal static void RunWithNoSite(this IHost app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
    {
        if (Current.Value != null)
            return;
        using var site = app.Services.GetRequiredService<ISiteScope>().UseNoSite();
        RunInScope(app, throwOnError, failed, run);
    }

    private static void RunIsolated(IHost app, Guid tenantId, Action<Exception> failed, Action<IServiceProvider> run)
    {
        var stopping = app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        try
        {
            RunInScope(app, throwOnError: true, failed, run);
        }
        catch (Exception) when (!stopping.IsCancellationRequested)
        {
            app.Services.GetRequiredService<ITenantProvisioner>().MarkUnavailableAsync(tenantId, stopping).GetAwaiter().GetResult();
        }
    }

    private static void RunInScope(IHost app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
        => Guard(throwOnError, failed, () =>
        {
            using var scope = app.Services.CreateScope();
            run(scope.ServiceProvider);
        });

    private static void Guard(bool throwOnError, Action<Exception> failed, Action run)
    {
        try
        {
            run();
        }
        catch (Exception ex)
        {
            failed(ex);
            if (Current.Value is { } subset)
                subset.Failures++;
            if (throwOnError)
                throw;
        }
    }
}
