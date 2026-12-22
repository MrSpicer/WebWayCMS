using System.Security.Claims;

using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// The scoped <see cref="IAccessChangeRecorder"/>: it keeps the scope's changes, notes who made them and where at the first
/// one, and tells the handlers when the scope is disposed (the end of the request, tool call or boot step). A rule removed
/// and added again under the same id is one <see cref="AccessChangeKind.RuleChanged"/>.
/// </summary>
public sealed class AccessChangeRecorder : IAccessChangeRecorder, IAsyncDisposable, IDisposable
{
    private readonly ILogger _logger = Log.ForContext<AccessChangeRecorder>();
    private readonly IServiceScopeFactory _scopes;
    private readonly IContentActorContext? _actors;
    private readonly ISiteContext? _site;
    private readonly ITenantContext? _tenant;
    private readonly TimeProvider _clock;
    private readonly List<AccessChange> _changes = [];
    private string? _actorUserId;
    private Guid? _actorTokenId;
    private Guid? _siteId;
    private Guid? _tenantId;
    private DateTime _occurredUtc;

    public AccessChangeRecorder(
        IServiceScopeFactory scopes, IContentActorContext? actors = null, ISiteContext? site = null, ITenantContext? tenant = null,
        TimeProvider? clock = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _actors = actors;
        _site = site;
        _tenant = tenant;
        _clock = clock ?? TimeProvider.System;
    }

    public void Record(AccessChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_changes)
        {
            if (_changes.Count == 0)
                NoteActorAndPlace();
            var removed = change.Kind == AccessChangeKind.RuleAdded
                ? _changes.FindLastIndex(c => c.Kind == AccessChangeKind.RuleRemoved && c.RuleBefore!.Id == change.RuleAfter!.Id)
                : -1;
            if (removed >= 0)
                _changes[removed] = AccessChange.RuleChanged(_changes[removed].RuleBefore!, change.RuleAfter!);
            else
                _changes.Add(change);
        }
    }

    public async ValueTask DisposeAsync() => await DispatchAsync();

    public void Dispose() => Task.Run(DispatchAsync).GetAwaiter().GetResult();

    /// <summary>Tells every handler the changes, once, on a fresh scope in the site of the changes.</summary>
    private async Task DispatchAsync()
    {
        AccessChangeEvent accessEvent;
        lock (_changes)
        {
            if (_changes.Count == 0)
                return;
            accessEvent = new AccessChangeEvent(_changes.ToList(), _actorUserId, _actorTokenId, _siteId, _tenantId, _occurredUtc);
            _changes.Clear();
        }
        try
        {
            using var site = _siteId is { } siteId ? new SiteScope().Use(siteId) : new SiteScope().UseNoSite();
            await using var scope = _scopes.CreateAsyncScope();
            foreach (var handler in scope.ServiceProvider.GetServices<IAccessChangeHandler>())
            {
                try
                {
                    await handler.HandleAsync(accessEvent, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Access change handler {Handler} failed for {Count} change(s)", handler.GetType().Name,
                        accessEvent.Changes.Count);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Access changes could not be told to their handlers ({Count} change(s))", accessEvent.Changes.Count);
        }
    }

    private void NoteActorAndPlace()
    {
        _occurredUtc = _clock.GetUtcNow().UtcDateTime;
        var actor = _actors?.Current;
        if (actor is { IsSystem: false, Principal: { } principal })
        {
            _actorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            _actorTokenId = Guid.TryParse(principal.FindFirstValue(PermissionSubject.TokenIdClaim), out var token) ? token : null;
        }
        _siteId = SiteOrNull();
        _tenantId = _tenant?.TenantId;
    }

    private Guid? SiteOrNull()
    {
        try
        {
            return _site?.SiteId;
        }
        catch (InvalidOperationException)
        {
            // Work with no site scope (a boot step for the whole installation).
            return null;
        }
    }
}
