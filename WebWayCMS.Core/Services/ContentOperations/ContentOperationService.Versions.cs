using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>Version history.</summary>
public sealed partial class ContentOperationService
{
    /// <summary>The type's handler when it keeps version history.</summary>
    private (IAdminCrudHandler? Handler, ContentOperationError? Error) ResolveVersioned(string contentType)
        => _registry.GetHandler(contentType) is not { } handler ? (null, UnknownType(contentType))
            : handler.SupportsVersionHistory ? (handler, null)
            : (null, NotSupported($"Content type '{contentType}' does not support version history."));

    public Task<ContentOperationResult<VersionHistoryViewModel>> ListVersionsAsync(
        ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => ReadAsync<VersionHistoryViewModel>(caller, async variant =>
        {
            var (handler, error) = ResolveVersioned(contentType);
            if (error != null)
                return error;
            if (await ContentOperationRules.RefuseViewAsync(caller.User, _items, contentType, id, ct) is { } refused)
                return refused;
            var history = await handler!.GetVersionHistoryViewModelAsync(id, ct);
            if (history == null)
                return new ContentOperationError(ContentFailureKind.NotFound, $"No version history found for nodeId '{id}'.");
            // The selected variant's history (its version numbers count up separately from the other languages').
            history.RestrictToVariant(variant);
            return history;
        });

    public Task<ContentOperationResult<object>> GetVersionAsync(
        ContentOperationCaller caller, string contentType, Guid versionId, CancellationToken ct = default)
        => ReadAsync<object>(caller, async _ =>
        {
            var (handler, error) = ResolveVersioned(contentType);
            if (error != null)
                return error;
            var (node, refused) = await ContentOperationRules.VersionNodeAsync(caller.User, _items, versionId, ct);
            if (refused != null)
                return refused;
            var form = await handler!.GetRestoreVersionViewModelAsync(versionId, ct);
            if (form == null)
                return ContentOperationRules.VersionNotFound(versionId);
            return await FormAsync(handler, _fields, node, form, ct);
        });

    public Task<ContentOperationResult<AdminSaveResult>> RestoreVersionAsync(
        ContentOperationCaller caller, string contentType, Guid versionId, int? expectedVersionNumber = null, CancellationToken ct = default)
        => OnVersionAsync<AdminSaveResult>(caller, contentType, ContentLifecycleAction.Restore, async handler =>
        {
            using var written = SavedVersionScope.Begin();
            var result = expectedVersionNumber.HasValue
                ? await handler.RestoreVersionAsync(versionId, expectedVersionNumber, ct)
                : await handler.RestoreVersionAsync(versionId, ct);
            if (result is { Success: false, ErrorMessage: IAdminCrudHandler.VersionNotFoundMessage })
                return ContentOperationRules.VersionNotFound(versionId);
            var node = _items == null ? null : await _items.NodeOfVersionAsync(versionId, ct);
            var variant = node == null ? null : await _items!.VariantOfVersionAsync(versionId, ct);
            var answer = Saved(result, written, node, variant ?? ContentVariant.Default) with { NodeId = node };
            return result.Success && node is { } id && variant is { } restored && answer.VersionNumber == null
                ? answer with { VersionNumber = await RestoredNumberAsync(handler, id, restored, ct) }
                : answer;
        }, ct);

    /// <summary>
    /// The item's version number after a restore whose handler reported none, in the restored version's own language and
    /// segment: the restore writes there, whatever variant the caller named, and each variant counts its versions separately.
    /// </summary>
    private async Task<int?> RestoredNumberAsync(IAdminCrudHandler handler, Guid nodeId, ContentVariant variant, CancellationToken ct)
    {
        using var scope = _variantScope?.Use(variant);
        return VersionNumberOf(await handler.GetUpsertViewModelAsync(nodeId, QueryCollection.Empty, ct));
    }

    public Task<ContentOperationResult<ContentDeletion>> DeleteVersionAsync(
        ContentOperationCaller caller, string contentType, Guid versionId, CancellationToken ct = default)
        => OnVersionAsync<ContentDeletion>(caller, contentType, ContentLifecycleAction.DeleteVersion, async handler =>
        {
            var (success, message) = await handler.TryDeleteVersionAsync(versionId, ct);
            if (success)
                return new ContentDeletion(true);
            if (message != IAdminCrudHandler.VersionNotDeletedMessage)
                return new ContentOperationError(ContentFailures.Of(message), message ?? "The version could not be deleted.");
            // The ordinary refusal: the latest version is always kept, or there is no such version.
            var unknown = _items != null && await _items.NodeOfVersionAsync(versionId, ct) == null;
            return new ContentOperationResult<ContentDeletion>
            {
                Value = new ContentDeletion(false),
                Error = unknown ? ContentOperationRules.VersionNotFound(versionId) : new ContentOperationError(ContentFailureKind.Refused, message),
            };
        }, ct);

    private Task<ContentOperationResult<T>> OnVersionAsync<T>(
        ContentOperationCaller caller, string contentType, ContentLifecycleAction action,
        Func<IAdminCrudHandler, Task<ContentOperationResult<T>>> work, CancellationToken ct)
        => InVariantAsync<T>(caller, async _ =>
        {
            var (handler, error) = ResolveVersioned(contentType);
            if (error != null)
                return error;
            if (await ContentOperationRules.RefuseAsync(handler!, new ContentOperation(action, handler!.ContentType), _lifecycle, ct) is { } refused)
                return refused;
            return await work(handler);
        });
}
