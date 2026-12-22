using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// The admin's authorization guard: a content action needs its content permissions (<see cref="PermissionsFor"/>) on the
/// item, for the actor, by the permission rules. The item's component (its widget or page type,
/// <see cref="IContentComponentDescriber"/>) is a target too; a save that gives the item another component also needs a create
/// of that component (using it). The system is always allowed.
/// </summary>
public sealed class PermissionLifecycleGuard : IContentAuthorizationGuard
{
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IReadOnlyList<IContentComponentDescriber> _components;

    public PermissionLifecycleGuard(
        IPermissionService permissions, IContentAncestry ancestry, IEnumerable<IContentComponentDescriber>? components = null)
    {
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _components = components?.ToList() ?? [];
    }

    public async Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Actor.IsSystem)
            return ContentGuardDecision.Allow;

        var subject = PermissionSubject.From(request.Actor.Principal);
        var target = await TargetAsync(request, subject, ct);
        var checks = PermissionsFor(request.Action, request.NodeId == null).Select(p => target with { Permission = p }).ToList();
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
            if (!decision.Allowed)
                return ContentGuardDecision.Deny(ContentLifecycle.DeniedMessage(request.Action));
        }
        return ContentGuardDecision.Allow;
    }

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
    /// parent leads its ancestors; a create's creator is the actor. A zone item's page or layout is always an ancestor.
    /// </summary>
    private async Task<PermissionRequest> TargetAsync(ContentLifecycleRequest request, PermissionSubject subject, CancellationToken ct)
    {
        Guid? nodeId = request.Action == ContentLifecycleAction.Reorder ? null : request.NodeId;
        List<Guid> ancestors = [];
        string? createdBy = subject.UserId;
        Data.Models.ContentVersionState? state = null;
        if (nodeId is { } node)
        {
            var facts = await _ancestry.DescribeAsync(node, request.Variant, ct);
            ancestors.AddRange(facts.Ancestors);
            createdBy = facts.CreatedBy;
            state = facts.State;
        }
        else if (request.NodeId is { } parent)
        {
            ancestors.Add(parent);
            ancestors.AddRange(await _ancestry.AncestorsAsync(parent, ct));
        }
        if (request.RootNodeId is { } root && root != nodeId && !ancestors.Contains(root))
            ancestors.Add(root);

        return new PermissionRequest(string.Empty)
        {
            ContentType = request.ContentTypeKey,
            NodeId = nodeId,
            Ancestors = ancestors,
            Culture = request.Variant.Culture,
            Segment = request.Variant.Segment,
            State = state,
            CreatedBy = createdBy,
        };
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
        _ => [ContentPermissions.Edit, ContentPermissions.Publish],
    };
}
