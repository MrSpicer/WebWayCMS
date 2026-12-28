using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>The recycle bin, over the same <see cref="IRecycleBinService"/> as the admin's Recycle bin page.</summary>
public sealed partial class ContentOperationService
{
    /// <summary>The most recycle bin entries one page returns.</summary>
    public const int MaxDeletedTake = 200;

    private IRecycleBinService Bin => _bin ?? throw new InvalidOperationException("The recycle bin service is not registered.");

    public Task<ContentOperationResult<DeletedContentPage>> ListDeletedAsync(
        ContentOperationCaller caller, string? contentType, int skip, int take, CancellationToken ct = default)
        => ReadAsync<DeletedContentPage>(caller, async _ =>
        {
            skip = Math.Max(0, skip);
            take = Math.Clamp(take, 1, MaxDeletedTake);
            var page = await Bin.ListAsync(new RecycleBinListQuery(string.IsNullOrWhiteSpace(contentType) ? null : contentType, skip, take), ct);
            return new DeletedContentPage(
                page.Entries.Select(e => new DeletedContentEntry(
                    e.Id, e.NodeId, e.ContentTypeKey, e.Title, e.Culture, e.Segment, e.DeletedUtc, e.DeletedBy, Math.Max(1, e.Members.Count))).ToList(),
                page.Total, skip, take);
        });

    public Task<ContentOperationResult<RestoredContent>> RestoreDeletedAsync(
        ContentOperationCaller caller, Guid entryId, Guid? newParentId = null, bool toTopLevel = false, CancellationToken ct = default)
        => InVariantAsync<RestoredContent>(caller, async _ =>
        {
            RestoredParent? parent = newParentId is { } chosen ? new RestoredParent(chosen) : toTopLevel ? new RestoredParent(null) : null;
            var result = await Bin.RestoreAsync(entryId, parent, ct);
            if (result.NeedsParent)
                return new ContentOperationError(ContentFailureKind.Refused,
                    $"{result.ErrorMessage} Pass newParentId (or toTopLevel when its type needs no parent).");
            if (!result.Success)
                return new ContentOperationError(ContentFailures.Of(result.ErrorMessage), result.ErrorMessage ?? "It could not be restored.");
            return new RestoredContent(result.NodeId ?? Guid.Empty, result.Notice);
        });

    public Task<ContentOperationResult<ContentDeletion>> PurgeDeletedAsync(
        ContentOperationCaller caller, Guid entryId, CancellationToken ct = default)
        => InVariantAsync<ContentDeletion>(caller, async _ =>
        {
            var (success, error) = await Bin.PurgeAsync(entryId, ct);
            return success
                ? new ContentDeletion(true)
                : new ContentOperationError(ContentFailures.Of(error), error ?? RecycleBinStore.PurgeFailedMessage);
        });

    public Task<ContentOperationResult<RecycleBinPurge>> EmptyRecycleBinAsync(ContentOperationCaller caller, CancellationToken ct = default)
        => InVariantAsync<RecycleBinPurge>(caller, async _ =>
        {
            if (await ContentOperationRules.RefusePermissionAsync(caller.User, _permissions, KernelPermissions.EmptyRecycleBin, ct) is { } refused)
                return refused;
            var (purged, kept) = await Bin.EmptyAsync(ct: ct);
            return new RecycleBinPurge(purged, kept);
        });
}
