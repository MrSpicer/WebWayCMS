using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Review;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// The admin's authorization guard: a content action needs its content permissions (<see cref="PermissionsFor"/>) on the
/// item, for the actor, by the permission rules. The item's component (its widget or page type,
/// <see cref="IContentComponentDescriber"/>) is a target too; a save that gives the item another component also needs a create
/// of that component (using it), and an action that puts the item under another parent needs a create there. Approving one's own change also needs <see cref="ContentPermissions.ApproveOwn"/>, and a type
/// that needs approval (<see cref="IContentReviewPolicy"/>) is published only from an approved draft. A purge from the recycle bin
/// is also allowed to who may empty it and to the owner of everything it deletes. The system is always allowed.
/// </summary>
public sealed class PermissionLifecycleGuard : IContentAuthorizationGuard
{
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IReadOnlyList<IContentComponentDescriber> _components;
    private readonly IContentReviewPolicy? _review;
    private readonly IRecycleBinStore? _bin;

    /// <summary>A publish of a type that needs approval, of a draft not yet approved.</summary>
    public const string ApprovalRequiredMessage = "This draft must be approved before it is published.";

    /// <param name="review">Which types need approval before a publish; null when none does.</param>
    /// <param name="bin">The recycle bin, for a purge by the owner of what it deletes; null without one.</param>
    public PermissionLifecycleGuard(
        IPermissionService permissions, IContentAncestry ancestry, IEnumerable<IContentComponentDescriber>? components = null,
        IContentReviewPolicy? review = null, IRecycleBinStore? bin = null)
    {
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _components = components?.ToList() ?? [];
        _review = review;
        _bin = bin;
    }

    public async Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Actor.IsSystem)
            return ContentGuardDecision.Allow;

        var subject = PermissionSubject.From(request.Actor.Principal);
        var (target, author) = await TargetAsync(request, subject, ct);
        // A type that needs approval is published only from an approved draft (a system Admin with full access may publish
        // any); an item not saved yet has none.
        if (request.Action == ContentLifecycleAction.Publish && !subject.HasAllRights
            && (request.NodeId == null || target.State is ContentVersionState.Draft or ContentVersionState.InReview)
            && _review?.RequiresApproval(request.ContentTypeKey) == true)
            return ContentGuardDecision.Deny(ApprovalRequiredMessage);

        var checks = PermissionsFor(request.Action, request.NodeId == null).Select(p => target with { Permission = p }).ToList();
        // Approving one's own change also needs "approve own changes".
        if (request.Action == ContentLifecycleAction.Approve && subject.UserId != null
            && string.Equals(author, subject.UserId, StringComparison.OrdinalIgnoreCase))
            checks.Add(target with { Permission = ContentPermissions.ApproveOwn });
        // Under another parent: what a create there needs.
        if (request.Action != ContentLifecycleAction.Reorder && request.NodeId != null && request.ParentNodeId is { } newParent)
            checks.Add(target with
            {
                Permission = ContentPermissions.Create,
                NodeId = null,
                Ancestors = [newParent, .. await _ancestry.AncestorsAsync(newParent, ct)],
                State = null,
                CreatedBy = subject.UserId,
            });
        if (await ComponentAsync(request, ct) is { } component)
        {
            checks = checks.Select(c => c with { ComponentKind = component.Kind, ComponentKey = component.Stored ?? component.Written }).ToList();
            if (request.Action == ContentLifecycleAction.Save && component.Stored != null && component.Written != null
                && !string.Equals(component.Stored, component.Written, StringComparison.OrdinalIgnoreCase))
                checks.Add(target with { Permission = ContentPermissions.Create, ComponentKind = component.Kind, ComponentKey = component.Written });
        }
        foreach (var check in checks)
        {
            var decision = await _permissions.CheckAsync(subject, check, ct);
            if (!decision.Allowed && !(request.Action == ContentLifecycleAction.Purge && await MayPurgeAnywayAsync(request, subject, ct)))
                return ContentGuardDecision.Deny(ContentLifecycle.DeniedMessage(request.Action));
        }
        return ContentGuardDecision.Allow;
    }

    /// <summary>
    /// A purge without <see cref="ContentPermissions.Purge"/>: allowed to who may empty the bin, and to who created every
    /// content item the entry holds (a page's zones and widgets count as the page's).
    /// </summary>
    private async Task<bool> MayPurgeAnywayAsync(ContentLifecycleRequest request, PermissionSubject subject, CancellationToken ct)
    {
        if ((await _permissions.CheckAsync(subject, new PermissionRequest(KernelPermissions.EmptyRecycleBin), ct)).Allowed)
            return true;
        if (subject.UserId == null || _bin == null || request.RecycleBinEntryId is not { } entryId
            || await _bin.GetAsync(entryId, ct) is not { } entry)
            return false;

        var content = entry.Culture != null
            ? [entry.NodeId]
            : (await _bin.GetMemberTypesAsync(entry, ct)).Where(m => !IsZoneStructure(m.Value)).Select(m => m.Key).ToList();
        var facts = await _ancestry.DescribeManyAsync(content, request.Variant, ct);
        return content.Count > 0 && content.All(id =>
            facts.TryGetValue(id, out var item) && string.Equals(item.CreatedBy, subject.UserId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsZoneStructure(string contentType)
        => string.Equals(contentType, "contentzones", StringComparison.OrdinalIgnoreCase)
        || string.Equals(contentType, "contentzoneitems", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The item's component: the one it has (an existing item's current draft) and the one the write names; null for a type
    /// without components or when neither is known. A reorder acts on children of several components, so it names none.
    /// </summary>
    private async Task<(PermissionTargetKind Kind, string? Stored, string? Written)?> ComponentAsync(
        ContentLifecycleRequest request, CancellationToken ct)
    {
        if (request.Action == ContentLifecycleAction.Reorder
            || _components.FirstOrDefault(c => string.Equals(c.ContentType, request.ContentTypeKey, StringComparison.OrdinalIgnoreCase)) is not { } describer)
            return null;
        var stored = request.NodeId is { } node ? await describer.CurrentKeyAsync(node, ct) : null;
        var written = string.IsNullOrEmpty(request.ComponentKey) ? null : request.ComponentKey;
        return string.IsNullOrEmpty(stored) && written == null ? null : (describer.Kind, string.IsNullOrEmpty(stored) ? null : stored, written);
    }

    /// <summary>
    /// The item the request acts on. A reorder acts on the children of <see cref="ContentLifecycleRequest.NodeId"/>, so the
    /// parent leads its ancestors, as a create's parent does when it is named; a create's creator is the actor. A zone item's
    /// page or layout is always an ancestor.
    /// </summary>
    /// <summary>The item the action is on (or the parent a create is under), and who made its current draft.</summary>
    private async Task<(PermissionRequest Target, string? Author)> TargetAsync(
        ContentLifecycleRequest request, PermissionSubject subject, CancellationToken ct)
    {
        Guid? nodeId = request.Action == ContentLifecycleAction.Reorder ? null : request.NodeId;
        List<Guid> ancestors = [];
        string? createdBy = subject.UserId;
        string? author = null;
        ContentVersionState? state = null;
        if (nodeId is { } node)
        {
            var facts = await _ancestry.DescribeAsync(node, request.Variant, ct);
            ancestors.AddRange(facts.Ancestors);
            createdBy = facts.CreatedBy;
            state = facts.State;
            author = facts.Author;
        }
        else if ((request.NodeId ?? request.ParentNodeId) is { } parent)
        {
            ancestors.Add(parent);
            ancestors.AddRange(await _ancestry.AncestorsAsync(parent, ct));
        }
        if (request.RootNodeId is { } root && root != nodeId && !ancestors.Contains(root))
            ancestors.Add(root);

        return (new PermissionRequest(string.Empty)
        {
            ContentType = request.ContentTypeKey,
            NodeId = nodeId,
            Ancestors = ancestors,
            Culture = request.Variant.Culture,
            Segment = request.Variant.Segment,
            State = state,
            CreatedBy = createdBy,
        }, author);
    }

    /// <summary>The content permissions <paramref name="action"/> needs, all of them.</summary>
    public static IReadOnlyList<string> PermissionsFor(ContentLifecycleAction action, bool isCreate) => action switch
    {
        ContentLifecycleAction.Save => [isCreate ? ContentPermissions.Create : ContentPermissions.Edit],
        ContentLifecycleAction.Publish => [ContentPermissions.Publish],
        ContentLifecycleAction.Unpublish => [ContentPermissions.Unpublish],
        ContentLifecycleAction.Restore => [ContentPermissions.Restore],
        ContentLifecycleAction.Delete or ContentLifecycleAction.DeleteVersion or ContentLifecycleAction.DeleteVariant => [ContentPermissions.Delete],
        ContentLifecycleAction.Move or ContentLifecycleAction.Reorder => [ContentPermissions.Move],
        ContentLifecycleAction.CreateVariant => [ContentPermissions.Create],
        ContentLifecycleAction.Revert => [ContentPermissions.Restore, ContentPermissions.Publish],
        ContentLifecycleAction.Submit => [ContentPermissions.Submit],
        ContentLifecycleAction.Approve => [ContentPermissions.Approve],
        ContentLifecycleAction.Reject => [ContentPermissions.Reject],
        ContentLifecycleAction.RestoreDeleted => [ContentPermissions.RestoreDeleted],
        ContentLifecycleAction.Purge => [ContentPermissions.Purge],
        ContentLifecycleAction.Redact => [ContentPermissions.Redact],
        _ => [ContentPermissions.Edit, ContentPermissions.Publish],
    };
}
