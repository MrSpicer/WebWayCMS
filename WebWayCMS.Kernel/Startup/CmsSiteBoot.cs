using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>Runs boot work in its sites, each time in that site's <see cref="ISiteScope"/> and on a DI scope of its own.</summary>
internal static class CmsSiteBoot
{
    /// <summary>
    /// Runs <paramref name="run"/> once for every site, the default one first; once with no site when none exists (the
    /// site step was skipped), where creating site content throws. A failure is handed to <paramref name="failed"/>; it
    /// stops the boot when <paramref name="throwOnError"/>, else the next site runs. Sites of a tenant that is not active
    /// are skipped, and where a failure would stop the boot, one of a non-default tenant only marks that tenant unavailable.
    /// </summary>
    internal static void ForEachSite(this WebApplication app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
    {
        var registry = app.Services.GetRequiredService<ISiteRegistry>();
        IReadOnlyList<Guid> siteIds = [];
        Guard(throwOnError, failed, () => siteIds = registry.SiteIds);
        if (siteIds.Count == 0)
        {
            app.RunWithNoSite(throwOnError, failed, run);
            return;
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
    internal static void RunWithNoSite(this WebApplication app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
    {
        using var site = app.Services.GetRequiredService<ISiteScope>().UseNoSite();
        RunInScope(app, throwOnError, failed, run);
    }

    private static void RunIsolated(WebApplication app, Guid tenantId, Action<Exception> failed, Action<IServiceProvider> run)
    {
        var stopping = app.Lifetime.ApplicationStopping;
        try
        {
            RunInScope(app, throwOnError: true, failed, run);
        }
        catch (Exception) when (!stopping.IsCancellationRequested)
        {
            app.Services.GetRequiredService<ITenantProvisioner>().MarkUnavailableAsync(tenantId, stopping).GetAwaiter().GetResult();
        }
    }

    private static void RunInScope(WebApplication app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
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
            if (throwOnError)
                throw;
        }
    }
}
