using System.Collections.Concurrent;
using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Scheduling;

/// <summary>
/// The default <see cref="IScheduledPublishingRunner"/> (a singleton). Each due schedule runs on a fresh DI scope
/// through its content type's write handler (<see cref="IContentWriteHandler.PublishAsync"/> /
/// <see cref="IContentWriteHandler.UnpublishAsync"/>), so the lifecycle gate, a page's zone and route cascade, the cache
/// bump and the lifecycle event all apply as for a click in the admin. It acts as the user who set the date (the
/// gate checks that user's current roles), or as the system when the system set it. A schedule that cannot run
/// stays due: it is retried every tick and logged once per process (and again after it succeeds and fails anew).
/// </summary>
public sealed class ScheduledPublishingRunner : IScheduledPublishingRunner
{
    /// <summary>How many schedules one run handles at most (plus the ones already known to fail, so they never starve the rest).</summary>
    public const int BatchSize = 100;

    internal const string NoHandlerMessage = "No admin handler publishes this content type.";
    internal const string UnusableUserMessage = "The user who scheduled it is missing, locked out or has not confirmed their email address.";

    private readonly IServiceScopeFactory _scopes;
    private readonly ConcurrentDictionary<(Guid VersionId, ScheduledActionKind Kind), byte> _failing = new();
    private readonly ILogger _logger = Log.ForContext<ScheduledPublishingRunner>();

    public ScheduledPublishingRunner(IServiceScopeFactory scopes)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
    }

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        IReadOnlyList<ScheduledAction> due;
        using (var scope = _scopes.CreateScope())
        {
            due = await scope.ServiceProvider.GetRequiredService<IContentScheduleStore>()
                .FindDueAsync(DateTime.UtcNow, BatchSize + _failing.Count, ct);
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
            var principal = await PrincipalForAsync(services, userId.Value);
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

    /// <summary>
    /// The user's principal as a sign-in would build it (current roles), or null when the account can't act: the
    /// same rule as an MCP token (missing, locked out — which a soft delete is — or email not confirmed).
    /// </summary>
    private static async Task<ClaimsPrincipal?> PrincipalForAsync(IServiceProvider services, Guid userId)
    {
        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        if (user == null || await users.IsLockedOutAsync(user) || !await users.IsEmailConfirmedAsync(user))
            return null;
        return await services.GetRequiredService<IUserClaimsPrincipalFactory<IdentityUser>>().CreateAsync(user);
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
