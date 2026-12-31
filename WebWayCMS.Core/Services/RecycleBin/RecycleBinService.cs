using System.Linq.Expressions;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Services.RecycleBin;

/// <inheritdoc cref="IRecycleBinService"/>
/// <remarks>
/// The transaction is opened outside the gate, so a restore or purge that fails after it began writing is rolled back
/// whole. A purge's own deletes run as the system (<see cref="IContentDeleteService.PurgeAsync"/>): the gate has decided.
/// </remarks>
public sealed class RecycleBinService : IRecycleBinService
{
    public const string NewParentRequiredMessage = "Choose where to restore it: it needs a parent.";
    public const string NewParentNotFoundMessage = "The chosen parent was not found.";
    public const string NewParentInsideMessage = "It can't be restored under itself or one of its own items.";
    public const string NewParentTypeMessage = "It can't be restored under that kind of item.";

    private readonly IRecycleBinStore _bin;
    private readonly IContentDeleteService _deletes;
    private readonly IContentLifecycle _lifecycle;
    private readonly ICmsTransaction _transaction;
    private readonly ContentRelationRegistry _relations;
    private readonly IContentActorContext _actors;
    private readonly IContentPermissionFilters? _filters;
    private readonly IPermissionService? _permissions;

    public RecycleBinService(
        IRecycleBinStore bin, IContentDeleteService deletes, IContentLifecycle lifecycle, ICmsTransaction transaction,
        ContentRelationRegistry relations, IContentActorContext actors, IContentPermissionFilters? filters = null,
        IPermissionService? permissions = null)
    {
        _bin = bin ?? throw new ArgumentNullException(nameof(bin));
        _deletes = deletes ?? throw new ArgumentNullException(nameof(deletes));
        _lifecycle = lifecycle ?? throw new ArgumentNullException(nameof(lifecycle));
        _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        _relations = relations ?? throw new ArgumentNullException(nameof(relations));
        _actors = actors ?? throw new ArgumentNullException(nameof(actors));
        _filters = filters;
        _permissions = permissions;
    }

    public async Task<RecycleBinPage> ListAsync(RecycleBinListQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (_filters is not { IsActive: true } filters || await MayEmptyAsync(ct))
            return await _bin.ListAsync(query, ct);

        Expression<Func<ContentVersion, bool>>? visible = null;
        foreach (var type in await _bin.ListContentTypesAsync(ct))
        {
            foreach (var permission in new[] { ContentPermissions.RestoreDeleted, ContentPermissions.Purge })
            {
                var ofType = (await filters.ForAsync(type, permission, ct)).OfType(type.ToLowerInvariant());
                visible = visible == null ? ofType : ContentPermissionFilter.Or(visible, ofType);
            }
        }
        return await _bin.ListAsync(query with
        {
            Visible = visible ?? (_ => false),
            CreatedBy = _actors.Current.UserId,
        }, ct);
    }

    /// <summary>Who may empty the bin may purge every entry, so sees them all.</summary>
    private async Task<bool> MayEmptyAsync(CancellationToken ct)
        => _permissions != null
           && (await _permissions.CheckAsync(PermissionSubject.From(_actors.Current.Principal), new PermissionRequest(KernelPermissions.EmptyRecycleBin), ct)).Allowed;

    public Task<IReadOnlyList<string>> ListContentTypesAsync(CancellationToken ct = default) => _bin.ListContentTypesAsync(ct);

    public async Task<RecycleBinRestoreResult> RestoreAsync(Guid entryId, RestoredParent? newParent = null, CancellationToken ct = default)
    {
        if (await _bin.GetAsync(entryId, ct) is not { } entry)
            return new RecycleBinRestoreResult(false, RecycleBinStore.NotInBinMessage);

        RecycleBinRestoreResult result = new(false);
        await _transaction.RunAsync(async token =>
        {
            result = await _lifecycle.RunAsync(Operation(ContentLifecycleAction.RestoreDeleted, entry) with { ParentNodeId = newParent?.NodeId }, async inner =>
            {
                if (newParent != null && await CheckParentAsync(entry, newParent, inner) is { } refused)
                    return new RecycleBinRestoreResult(false, refused);
                return await _bin.RestoreAsync(entry.Id, newParent, inner);
            }, reason => new RecycleBinRestoreResult(false, reason), token);
            return result.Success;
        }, ct);
        return result;
    }

    public async Task<RecycleBinRestoreOptions> GetRestoreOptionsAsync(Guid entryId, int take = 200, CancellationToken ct = default)
    {
        if (await _bin.GetAsync(entryId, ct) is not { } entry
            || await _bin.GetParentAsync(entry, ct) is not { } parent
            || await _bin.GetNodeAsync(parent, ct) != null)
            return RecycleBinRestoreOptions.None;

        var containments = Containments(entry.ContentTypeKey);
        var members = entry.Members.Select(m => m.NodeId).ToHashSet();
        var types = containments.Select(r => r.Attribute.TargetContentType).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var parents = types.Count == 0 ? [] : await _bin.ListParentOptionsAsync(types, take, ct);
        return new RecycleBinRestoreOptions(true, !containments.Any(r => r.Attribute.Required),
            parents.Where(p => !members.Contains(p.NodeId)).ToList());
    }

    public async Task<(bool Success, string? ErrorMessage)> PurgeAsync(Guid entryId, CancellationToken ct = default)
    {
        if (await _bin.GetAsync(entryId, ct) is not { } entry)
            return (false, RecycleBinStore.NotInBinMessage);
        return await _transaction.RunWithResultAsync(token => _lifecycle.RunAsync(
            Operation(ContentLifecycleAction.Purge, entry),
            inner => _deletes.PurgeAsync(entry.Id, inner),
            reason => (false, (string?)reason), token), ct);
    }

    public async Task<(int Purged, int Kept)> EmptyAsync(DateTime? deletedBefore = null, CancellationToken ct = default)
    {
        var purged = 0;
        var kept = 0;
        foreach (var id in await _bin.ListIdsAsync(deletedBefore, ct))
        {
            if ((await PurgeAsync(id, ct)).Success)
                purged++;
            else
                kept++;
        }
        return (purged, kept);
    }

    private static ContentOperation Operation(ContentLifecycleAction action, RecycleBinEntryDTO entry)
        => new(action, entry.ContentTypeKey, entry.NodeId,
            Variant: new ContentVariant(entry.Culture ?? string.Empty, entry.Segment ?? string.Empty),
            RecycleBinEntryId: entry.Id);

    /// <summary>Why <paramref name="parent"/> cannot take the restored item; null when it can.</summary>
    private async Task<string?> CheckParentAsync(RecycleBinEntryDTO entry, RestoredParent parent, CancellationToken ct)
    {
        var containments = Containments(entry.ContentTypeKey);
        if (parent.NodeId is not { } parentId)
            return containments.Any(r => r.Attribute.Required) ? NewParentRequiredMessage : null;
        if (entry.Members.Any(m => m.NodeId == parentId))
            return NewParentInsideMessage;
        if (await _bin.GetNodeAsync(parentId, ct) is not { IsDeleted: false } node)
            return NewParentNotFoundMessage;
        return containments.Any(r => RelationBinder.IsTargetType(node.ContentTypeKey, r.Attribute.TargetContentType))
            ? null
            : NewParentTypeMessage;
    }

    /// <summary>The containments a type declares, but a zone item's zone.</summary>
    private List<ContentRelationDeclaration> Containments(string contentType)
        => _relations.Get(contentType)
            .Where(r => r.Attribute.Kind == ContentRelationKind.Containment && r.Name != ZoneRelations.Zone)
            .ToList();
}
