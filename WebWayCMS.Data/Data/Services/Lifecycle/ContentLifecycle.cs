using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// The content lifecycle gate (scoped, both modes): runs actions past the guards, collects the store writes they
/// commit (it is the stores' <see cref="IContentChangeRecorder"/>) and hands each committed action to the handlers.
/// </summary>
/// <remarks>
/// A write inside a transaction counts once the outermost transaction commits
/// (<see cref="ContentLifecycleTransactionInterceptor"/> calls <see cref="OnTransactionCommittedAsync"/>) and is
/// dropped on a rollback. A write committed outside any action is logged as a warning (once per content type and
/// kind) and handed to the handlers as an ungated event, so an entry point that skips the gate is visible.
/// </remarks>
public sealed class ContentLifecycle : IContentLifecycle, IContentChangeRecorder
{
    /// <summary>The warning logged for a write committed outside any gated action.</summary>
    internal const string UngatedWarning =
        "Content write outside the lifecycle gate: {ContentChangeKind} of {ContentTypeKey} {NodeId}";

    private static readonly ConditionalWeakTable<CmsDbContext, ContentLifecycle> ByContext = new();
    private static readonly AsyncLocal<LifecycleRun?> CurrentRun = new();
    private static readonly ConcurrentDictionary<(string ContentTypeKey, ContentChangeKind Kind), bool> WarnedUngated = new();

    private readonly ILogger _logger = Log.ForContext<ContentLifecycle>();
    private readonly CmsDbContext _context;
    private readonly IContentActorContext _actors;
    private readonly IServiceProvider _services;
    private readonly IServiceScopeFactory _scopes;
    private readonly List<PendingChange> _pending = [];

    /// <param name="services">The scope's provider: guards are resolved from it when asked (they may depend on
    /// services that depend on the gate).</param>
    public ContentLifecycle(
        CmsDbContext context, IContentActorContext actors, IServiceProvider services, IServiceScopeFactory scopes)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _actors = actors ?? throw new ArgumentNullException(nameof(actors));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        ByContext.AddOrUpdate(context, this);
    }

    /// <summary>Whether a gated action is in progress on this async flow (its reads must see every item).</summary>
    internal static bool IsRunning => CurrentRun.Value is { Completed: false };

    /// <summary>The gate recording <paramref name="context"/>'s writes, if one was created for it.</summary>
    internal static ContentLifecycle? For(DbContext? context)
        => context is CmsDbContext cms && ByContext.TryGetValue(cms, out var lifecycle) ? lifecycle : null;

    public async Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
        => await CheckAsync(ContentLifecycleRequest.For(WithVariant(operation), _actors.Current), ct);

    /// <summary>
    /// <paramref name="operation"/> naming the variant it writes: its own when the caller named one, else the ambient
    /// write variant (<see cref="IContentVariantScope"/>; the admin switcher, MCP's culture/segment, the seeder), so a
    /// guard and an event always see which language or segment an action touches.
    /// </summary>
    private ContentOperation WithVariant(ContentOperation operation)
        => operation.Variant != ContentVariant.Default
            ? operation
            : operation with { Variant = _services.GetService<IContentVariantScope>()?.Current ?? ContentVariant.Default };

    public async Task<T> RunAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(denied);

        if (CurrentRun.Value is { Completed: false } current)
        {
            await CheckNestedAsync(operation, current, ct);
            return await work(ct);
        }

        var request = ContentLifecycleRequest.For(WithVariant(operation), _actors.Current);
        var decision = await CheckAsync(request, ct);
        if (!decision.Allowed)
            return Refuse(denied, decision.Reason ?? DeniedMessage(operation.Action));

        // Set here, the run flows into work and is gone again for the caller once this method returns.
        var run = new LifecycleRun(request);
        CurrentRun.Value = run;
        try
        {
            // A user's action is all or nothing: one refused item of a cascade rolls back what the action wrote. In a
            // caller's transaction the refusal is returned, and the caller's failed result rolls it back.
            if (request.Actor.IsSystem || _context.HasOpenTransaction)
            {
                var result = await work(ct);
                return run.Refusal is { } reason ? Refuse(denied, reason) : result;
            }
            return await InTransactionAsync(run, work, denied, ct);
        }
        catch (ContentLifecycleDeniedException refused)
        {
            return Refuse(denied, run.Refusal ?? refused.Message);
        }
        finally
        {
            run.Completed = true;
            CurrentRun.Value = null;
            if (run.Changes.Count > 0)
                await DispatchAsync(new ContentLifecycleEvent(request, run.Changes.ToList(), DateTime.UtcNow));
        }
    }

    /// <summary>
    /// A write nested in a user's action is checked on its own item too (each item of a cascade); a refusal stops the whole
    /// action. The system's writes, and the action's own item and action again, are not asked twice.
    /// </summary>
    private async Task CheckNestedAsync(ContentOperation operation, LifecycleRun run, CancellationToken ct)
    {
        var actor = _actors.Current;
        if (actor.IsSystem)
            return;
        var request = ContentLifecycleRequest.For(WithVariant(operation), actor);
        if (request.Action == run.Request.Action
            && request.NodeId == run.Request.NodeId
            && string.Equals(request.ContentTypeKey, run.Request.ContentTypeKey, StringComparison.Ordinal))
            return;
        var decision = await CheckAsync(request, ct);
        if (decision.Allowed)
            return;
        // Kept on the run as well, so a caller that swallows the exception still gets the action refused and rolled back.
        run.Refusal ??= decision.Reason ?? DeniedMessage(operation.Action);
        throw new ContentLifecycleDeniedException(run.Refusal);
    }

    /// <summary>
    /// Runs <paramref name="work"/> in a transaction of the gate's own: committed, or rolled back when it throws or an item
    /// of the action was refused.
    /// </summary>
    private async Task<T> InTransactionAsync<T>(LifecycleRun run, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(ct);
        T result;
        try
        {
            result = await work(ct);
        }
        catch
        {
            await RollbackAsync(transaction);
            throw;
        }
        if (run.Refusal is { } reason)
        {
            await RollbackAsync(transaction);
            return Refuse(denied, reason);
        }
        await transaction.CommitAsync(ct);
        return result;
    }

    /// <summary>The caller's answer to a refusal, which an open <see cref="LifecycleRefusalScope"/> hears of too.</summary>
    private static T Refuse<T>(Func<string, T> denied, string reason)
    {
        LifecycleRefusalScope.Report(reason);
        return denied(reason);
    }

    private async Task RollbackAsync(IDbContextTransaction transaction)
    {
        await transaction.RollbackAsync(CancellationToken.None);
        // The rollback restores the rows, not the change tracker: a later save must not replay the abandoned changes.
        _context.ChangeTracker.Clear();
    }

    public async Task<T> RunAsSystemAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
    {
        using var _ = _actors.UseSystem();
        return await RunAsync(operation, work, denied, ct);
    }

    public async Task RecordAsync(ContentChange change, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        var pending = new PendingChange(change, CurrentRun.Value, _actors.Current);
        if (_context.HasOpenTransaction)
        {
            _pending.Add(pending);
            return;
        }
        await CommitAsync([pending]);
    }

    /// <summary>The outermost transaction committed: its writes count now.</summary>
    internal async Task OnTransactionCommittedAsync()
    {
        if (_pending.Count == 0)
            return;
        var committed = _pending.ToList();
        _pending.Clear();
        await CommitAsync(committed);
    }

    /// <summary>The transaction rolled back or failed: its writes never happened.</summary>
    internal void OnTransactionEnded() => _pending.Clear();

    /// <summary>The refusal shown when a guard denies without a reason.</summary>
    public static string DeniedMessage(ContentLifecycleAction action)
        => $"You are not allowed to {Verb(action)} this content.";

    private static string Verb(ContentLifecycleAction action) => action switch
    {
        ContentLifecycleAction.Save => "save",
        ContentLifecycleAction.Publish => "publish",
        ContentLifecycleAction.Unpublish => "unpublish",
        ContentLifecycleAction.Restore => "restore",
        ContentLifecycleAction.Delete => "delete",
        ContentLifecycleAction.DeleteVersion => "delete versions of",
        ContentLifecycleAction.Move => "move",
        ContentLifecycleAction.Reorder => "reorder",
        ContentLifecycleAction.Revert => "revert",
        ContentLifecycleAction.CreateVariant => "create a variant of",
        ContentLifecycleAction.DeleteVariant => "delete a variant of",
        ContentLifecycleAction.Submit => "submit",
        ContentLifecycleAction.Approve => "approve",
        ContentLifecycleAction.Reject => "reject",
        ContentLifecycleAction.RestoreDeleted => "restore",
        ContentLifecycleAction.Purge => "permanently delete",
        ContentLifecycleAction.Redact => "redact",
        _ => "discard changes to"
    };

    private async Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct)
    {
        foreach (var guard in _services.GetServices<IContentLifecycleGuard>())
        {
            var decision = await guard.CheckAsync(request, ct);
            if (!decision.Allowed)
                return decision;
        }
        return ContentGuardDecision.Allow;
    }

    private async Task CommitAsync(IReadOnlyList<PendingChange> committed)
    {
        var late = new Dictionary<LifecycleRun, List<ContentChange>>();
        foreach (var item in committed)
        {
            switch (item.Run)
            {
                case { Completed: false } run:
                    run.Changes.Add(item.Change);
                    break;
                case { } run:
                    // The action already returned (its transaction outlived it): report these writes on their own.
                    if (!late.TryGetValue(run, out var changes))
                        late[run] = changes = [];
                    changes.Add(item.Change);
                    break;
                default:
                    await DispatchUngatedAsync(item);
                    break;
            }
        }

        foreach (var (run, changes) in late)
            await DispatchAsync(new ContentLifecycleEvent(run.Request, changes, DateTime.UtcNow));
    }

    private async Task DispatchUngatedAsync(PendingChange item)
    {
        var change = item.Change;
        if (WarnedUngated.TryAdd((change.ContentTypeKey, change.Kind), true))
            _logger.Warning(UngatedWarning, change.Kind, change.ContentTypeKey, change.NodeId);

        var request = new ContentLifecycleRequest(ActionOf(change.Kind), change.ContentTypeKey, change.NodeId, null, item.Actor, change.Variant);
        await DispatchAsync(new ContentLifecycleEvent(request, [change], DateTime.UtcNow, IsGated: false));
    }

    private static ContentLifecycleAction ActionOf(ContentChangeKind kind) => kind switch
    {
        ContentChangeKind.Published => ContentLifecycleAction.Publish,
        ContentChangeKind.Unpublished or ContentChangeKind.PublishReverted => ContentLifecycleAction.Unpublish,
        ContentChangeKind.Restored => ContentLifecycleAction.Restore,
        ContentChangeKind.Deleted => ContentLifecycleAction.Delete,
        ContentChangeKind.VersionDeleted => ContentLifecycleAction.DeleteVersion,
        ContentChangeKind.Submitted => ContentLifecycleAction.Submit,
        ContentChangeKind.Approved => ContentLifecycleAction.Approve,
        ContentChangeKind.Rejected => ContentLifecycleAction.Reject,
        ContentChangeKind.RestoredFromBin => ContentLifecycleAction.RestoreDeleted,
        ContentChangeKind.Purged => ContentLifecycleAction.Purge,
        ContentChangeKind.Redacted => ContentLifecycleAction.Redact,
        _ => ContentLifecycleAction.Save
    };

    /// <summary>
    /// Hands <paramref name="lifecycleEvent"/> to every handler on a fresh scope (never the writer's context), outside
    /// any action, so a handler's own writes are actions of their own, and in the site of the write. A handler's failure is logged and skipped.
    /// </summary>
    private async Task DispatchAsync(ContentLifecycleEvent lifecycleEvent)
    {
        CurrentRun.Value = null;
        SavedVersionScope.Leave();
        LifecycleRefusalScope.Leave();
        using var site = _context.CurrentSiteId is { } siteId ? new SiteScope().Use(siteId) : null;
        using var scope = _scopes.CreateScope();
        foreach (var handler in scope.ServiceProvider.GetServices<IContentLifecycleHandler>())
        {
            try
            {
                await handler.HandleAsync(lifecycleEvent, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Content lifecycle handler {Handler} failed for {Action} of {ContentTypeKey} {NodeId}",
                    handler.GetType().Name, lifecycleEvent.Request.Action, lifecycleEvent.Request.ContentTypeKey,
                    lifecycleEvent.Request.NodeId);
            }
        }
    }

    /// <summary>A gated action in progress on an async flow, and the writes it committed so far.</summary>
    private sealed class LifecycleRun(ContentLifecycleRequest request)
    {
        public ContentLifecycleRequest Request { get; } = request;

        public List<ContentChange> Changes { get; } = [];

        public bool Completed { get; set; }

        /// <summary>Why an item of the action was refused; the action is then refused as a whole.</summary>
        public string? Refusal { get; set; }
    }

    /// <summary>A recorded write, the action it was written in (if any) and the actor of the moment.</summary>
    private sealed record PendingChange(ContentChange Change, LifecycleRun? Run, ContentActor Actor);
}
