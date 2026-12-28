using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>Content placed under other content by a containment.</summary>
public sealed partial class ContentOperationService
{
    /// <summary>
    /// The child type's handler and the one containment that places it under the parent (named by the parent's relation when
    /// there are several).
    /// </summary>
    private (IAdminCrudHandler? Child, string? Relation, ContentOperationError? Error) ResolveContainment(ContentParent parent, string childType)
    {
        if (_registry.GetHandler(parent.ContentType) is not { } parentHandler)
            return (null, null, UnknownType(parent.ContentType));
        if (_registry.GetHandler(childType) is not { } child)
            return (null, null, UnknownType(childType));
        var candidates = (_relations?.GetContainmentsTargeting(parentHandler.ContentType) ?? [])
            .Where(d => string.Equals(d.SourceContentType, child.ContentType, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var matching = string.IsNullOrWhiteSpace(parent.Relation)
            ? candidates
            : candidates.Where(d => string.Equals(d.Name, parent.Relation, StringComparison.OrdinalIgnoreCase)).ToList();

        return matching.Count switch
        {
            1 => (child, matching[0].Name, null),
            0 => (null, null, NotSupported(candidates.Count == 0
                ? $"Content type '{child.ContentType}' is not placed under '{parentHandler.ContentType}' by any containment."
                : $"Content type '{child.ContentType}' has no containment '{parent.Relation}' under '{parentHandler.ContentType}'.")),
            _ => (null, null, new ContentOperationError(ContentFailureKind.Invalid,
                $"Content type '{child.ContentType}' is placed under '{parentHandler.ContentType}' by several relations " +
                $"({string.Join(", ", matching.Select(d => d.Name))}); pass relation.")),
        };
    }

    public Task<ContentOperationResult<IReadOnlyList<RelatedChild>>> ListChildrenAsync(
        ContentOperationCaller caller, ContentParent parent, string childType, CancellationToken ct = default)
        => ReadAsync<IReadOnlyList<RelatedChild>>(caller, async _ =>
        {
            var (child, relation, error) = ResolveContainment(parent, childType);
            return error != null
                ? error
                : new ContentOperationResult<IReadOnlyList<RelatedChild>>
                {
                    Value = await child!.GetRelatedChildrenAsync(relation!, parent.NodeId, ct),
                };
        });

    public Task<ContentOperationResult<bool>> ReorderChildrenAsync(
        ContentOperationCaller caller, ContentParent parent, string childType, IReadOnlyList<Guid> orderedIds, CancellationToken ct = default)
        => PlaceAsync(caller, parent, childType, ContentLifecycleAction.Reorder, parent.NodeId, "The reorder failed.",
            (child, relation) => child.ReorderRelatedAsync(relation, parent.NodeId, orderedIds, ct), ct);

    public Task<ContentOperationResult<bool>> MoveAsync(
        ContentOperationCaller caller, ContentParent target, string childType, Guid id, int? position = null, int? expectedVersionNumber = null,
        CancellationToken ct = default)
        => PlaceAsync(caller, target, childType, ContentLifecycleAction.Move, id, "The move failed.",
            (child, relation) => child.MoveRelatedAsync(relation, id, target.NodeId, position, expectedVersionNumber, ct), ct);

    private Task<ContentOperationResult<bool>> PlaceAsync(
        ContentOperationCaller caller, ContentParent parent, string childType, ContentLifecycleAction action, Guid nodeId, string failed,
        Func<IAdminCrudHandler, string, Task<(bool Success, string? ErrorMessage)>> place, CancellationToken ct)
        => InVariantAsync<bool>(caller, async variant =>
        {
            var (child, relation, error) = ResolveContainment(parent, childType);
            if (error != null)
                return error;
            if (await ContentOperationRules.RefuseAsync(child!, new ContentOperation(action, child!.ContentType, nodeId), _lifecycle, ct) is { } refused)
                return refused;
            using var written = SavedVersionScope.Begin();
            var (success, message) = await place(child, relation!);
            return success
                ? new ContentOperationResult<bool> { Value = true, VersionNumber = written.NumberOf(nodeId, variant) }
                : new ContentOperationError(await KindAsync(message, nodeId, ct), message ?? failed);
        });
}
