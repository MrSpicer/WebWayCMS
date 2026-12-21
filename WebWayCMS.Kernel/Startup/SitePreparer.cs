using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <inheritdoc cref="ISitePreparer"/>
internal sealed class SitePreparer : ISitePreparer
{
    private readonly IServiceProvider _services;
    private readonly bool _prepares;
    private readonly Action<IHost, bool> _steps;
    private readonly ILogger _logger = Log.ForContext<SitePreparer>();

    public SitePreparer(IServiceProvider services, IOptions<TenancyOptions> tenancy)
        : this(services, tenancy, CmsHostSetup.PrepareSites)
    {
    }

    internal SitePreparer(IServiceProvider services, IOptions<TenancyOptions> tenancy, Action<IHost, bool> steps)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _prepares = (tenancy ?? throw new ArgumentNullException(nameof(tenancy))).Value.PreparesDatabases;
        _steps = steps;
    }

    public async Task<bool> PrepareAsync(IReadOnlyCollection<Guid> siteIds, bool failsTenant, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(siteIds);
        if (!_prepares || siteIds.Count == 0
            || !_services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted.IsCancellationRequested)
            return true;

        try
        {
            // The steps are the boot's: they must not see the request, tenant or variant this one is asked from.
            Task<bool> run;
            using (ExecutionContext.SuppressFlow())
                run = Task.Run(() => RunAsync(siteIds, failsTenant, ct), ct);
            return await run;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Error(ex, "Preparing the sites {SiteIds} failed; the next start of a host prepares them.", siteIds);
            return false;
        }
    }

    private async Task<bool> RunAsync(IReadOnlyCollection<Guid> siteIds, bool failsTenant, CancellationToken ct)
    {
        // The installation's lock, the one a booting host holds while it prepares the same sites.
        await using var scope = _services.CreateAsyncScope();
        await using var held = scope.ServiceProvider.GetService<IProvisioningLock>() is { } provisioning
            ? await provisioning.AcquireAsync(ct)
            : null;

        using var subset = CmsSiteBoot.Only(siteIds);
        _steps(_services.GetRequiredService<IHost>(), failsTenant);
        return subset.Failures == 0;
    }
}
