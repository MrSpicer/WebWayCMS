using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Startup;

/// <summary>Runs boot work in its sites, each time in that site's <see cref="ISiteScope"/> and on a DI scope of its own.</summary>
internal static class CmsSiteBoot
{
    /// <summary>
    /// Runs <paramref name="run"/> once for every site, the default one first; once with no site when none exists (the
    /// site step was skipped), where creating site content throws. A failure is handed to <paramref name="failed"/>; it
    /// stops the boot when <paramref name="throwOnError"/>, else the next site runs.
    /// </summary>
    internal static void ForEachSite(this WebApplication app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
    {
        IReadOnlyList<Guid> siteIds = [];
        Guard(throwOnError, failed, () => siteIds = app.Services.GetRequiredService<ISiteRegistry>().SiteIds);
        if (siteIds.Count == 0)
        {
            app.RunWithNoSite(throwOnError, failed, run);
            return;
        }

        var sites = app.Services.GetRequiredService<ISiteScope>();
        foreach (var siteId in siteIds)
        {
            using var site = sites.Use(siteId);
            RunInScope(app, throwOnError, failed, run);
        }
    }

    /// <summary>Runs <paramref name="run"/> once, declared to belong to no site.</summary>
    internal static void RunWithNoSite(this WebApplication app, bool throwOnError, Action<Exception> failed, Action<IServiceProvider> run)
    {
        using var site = app.Services.GetRequiredService<ISiteScope>().UseNoSite();
        RunInScope(app, throwOnError, failed, run);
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
