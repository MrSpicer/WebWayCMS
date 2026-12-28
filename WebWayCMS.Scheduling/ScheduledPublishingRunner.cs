using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Users;

namespace WebWayCMS.Scheduling;

/// <summary>
/// The default <see cref="IScheduledPublishingRunner"/> (a singleton). Each due schedule runs on a fresh DI scope
/// through its content type's write handler (<see cref="IContentWriteHandler.PublishAsync"/> /
/// <see cref="IContentWriteHandler.UnpublishAsync"/>), so the lifecycle gate, a page's zone and route cascade, the cache
/// bump and the lifecycle event all apply as for a click in the admin. It acts as the user who set the date (the
/// gate checks that user's current roles), or as the system when the system set it. A schedule that cannot run
/// stays due: it is retried every tick and logged once per process (and again after it succeeds and fails anew).
/// Every site this host serves is run in turn, in its own <see cref="ISiteScope"/>, then what a tenant's sites share, once
/// per tenant in its database; one that fails as a whole does not stop the others.
/// </summary>
public sealed class ScheduledPublishingRunner : IScheduledPublishingRunner
{
    /// <summary>How many schedules one run handles at most per site (plus the ones already known to fail, so they never starve the rest).</summary>
    public const int BatchSize = 100;

    internal const string NoHandlerMessage = "No admin handler publishes this content type.";
    internal const string UnusableUserMessage = "The user who scheduled it is missing, locked out or has not confirmed their email address.";

    private readonly IServiceScopeFactory _scopes;
    private readonly ISiteRegistry? _sites;
    private readonly TenancyOptions _tenancy;
    private readonly ConcurrentDictionary<(Guid VersionId, ScheduledActionKind Kind), byte> _failing = new();
    private readonly ILogger _logger = Log.ForContext<ScheduledPublishingRunner>();

    /// <param name="sites">The sites to run; null: the current one only.</param>
    /// <param name="tenancy">The tenants and sites this host serves; null: all.</param>
    public ScheduledPublishingRunner(IServiceScopeFactory scopes, ISiteRegistry? sites = null, IOptions<TenancyOptions>? tenancy = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _sites = sites;
        _tenancy = tenancy?.Value ?? new TenancyOptions();
    }

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        if (_sites == null)
            return await RunPassAsync(tenantOnly: false, ct);

        var succeeded = 0;
        var failures = new List<Exception>();
        foreach (var siteId in _sites.ServedSites(_tenancy))
        {
            using var site = new SiteScope().Use(siteId);
            try
            {
                succeeded += await RunPassAsync(tenantOnly: false, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failures.Add(ex);
            }
        }

        foreach (var tenantId in _sites.TenantsToRun(_tenancy))
        {
            using var tenant = TenantOverrideScope.Use(tenantId);
            using var noSite = new SiteScope().UseNoSite();
            try
            {
                succeeded += await RunPassAsync(tenantOnly: true, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failures.Add(ex);
            }
        }

        return failures.Count == 0
            ? succeeded
            : throw new AggregateException("Scheduled publishing failed for a site or tenant.", failures);
    }

    /// <summary>Runs what is due in the current site, or (tenant-only) for tenant-scoped content in the current tenant.</summary>
    private async Task<int> RunPassAsync(bool tenantOnly, CancellationToken ct)
    {
        IReadOnlyList<ScheduledAction> due;
        using (var scope = _scopes.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IContentScheduleStore>();
            var take = BatchSize + _failing.Count;
            due = tenantOnly
                ? store is ITenantScheduleStore tenantStore ? await tenantStore.FindDueTenantAsync(DateTime.UtcNow, take, ct) : []
                : await store.FindDueAsync(DateTime.UtcNow, take, ct);
        }

        var succeeded = 0;
        foreach (var action in due)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var error = await RunAsync(action, ct);
                if (error == null)
                {
                    succeeded++;
                    _failing.TryRemove((action.VersionId, action.Kind), out _);
                }
                else
                {
                    ReportOnce(action, error, null);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                ReportOnce(action, ex.Message, ex);
            }
        }

        return succeeded;
    }

    /// <summary>Runs one schedule on its own scope; null when it succeeded, else why not.</summary>
    private async Task<string?> RunAsync(ScheduledAction action, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;

        var handler = services.GetRequiredService<IContentWriteHandlerRegistry>().GetHandler(action.ContentTypeKey);
        if (handler is not { SupportsPublishing: true })
            return NoHandlerMessage;

        var userId = await services.GetRequiredService<IContentScheduleStore>().FindSchedulerUserIdAsync(action, ct);
        IDisposable actor;
        if (userId == null)
        {
            actor = SystemActorScope.Begin();
        }
        else
        {
            var source = services.GetService<IUserPrincipalSource>();
            var principal = source == null ? null : await source.FindAsync(userId.Value, ct);
            if (principal == null)
                return UnusableUserMessage;
            actor = UserActorScope.Begin(principal);
        }

        AdminSaveResult result;
        using (actor)
        using (services.GetService<IContentVariantScope>()?.Use(new ContentVariant(action.Culture, action.Segment)))
        {
            result = action.Kind == ScheduledActionKind.Publish
                ? await handler.PublishAsync(action.NodeId, ct)
                : await handler.UnpublishAsync(action.NodeId, ct);
        }

        if (!result.Success)
            return result.ErrorMessage ?? "The write failed.";

        _logger.Information(
            "Scheduled {Kind} of {ContentType} {NodeId} (due {DueUtc:u}) done as {Actor}{Note}",
            action.Kind, action.ContentTypeKey, action.NodeId, action.DueUtc, (object?)userId ?? "the system",
            string.IsNullOrEmpty(result.ErrorMessage) ? string.Empty : ": " + result.ErrorMessage);
        return null;
    }

    private void ReportOnce(ScheduledAction action, string reason, Exception? ex)
    {
        if (!_failing.TryAdd((action.VersionId, action.Kind), 0))
            return;
        _logger.Warning(
            ex,
            "Scheduled {Kind} of {ContentType} {NodeId} (due {DueUtc:u}) did not run; retrying every tick: {Reason}",
            action.Kind, action.ContentTypeKey, action.NodeId, action.DueUtc, reason);
    }
}
