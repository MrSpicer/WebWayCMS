using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Models.Shared;

/// <summary>
/// Abstract base for a content type's <see cref="IAdminCrudHandler"/>: the lists, views, pickers and roles of its
/// admin screens on top of the type's <see cref="IContentWriteHandler"/>.
/// </summary>
/// <remarks>
/// Every write is delegated to the write handler, which runs it through the content lifecycle gate; none of them is
/// virtual, so an admin handler cannot write past the gate. To change how a type is written, override the
/// <c>…CoreAsync</c> hooks of its <see cref="ContentWriteHandler{TDto}"/>. <see cref="Store"/> is for list reads only.
/// </remarks>
public abstract class AdminCrudModel<TDto> : IAdminCrudHandler
    where TDto : class, IVersionedContent
{
    private readonly IContentWriteHandler _writes;

    /// <param name="writes">The type's write handler.</param>
    /// <param name="store">The type's store, for the admin lists and pickers.</param>
    /// <param name="variantScope">The ambient write variant (the admin's language/segment); null is the default variant.</param>
    protected AdminCrudModel(IContentWriteHandler writes, IContentStore<TDto> store, IContentVariantScope? variantScope = null)
    {
        _writes = writes ?? throw new ArgumentNullException(nameof(writes));
        Store = store ?? throw new ArgumentNullException(nameof(store));
        VariantScope = variantScope ?? new ContentVariantScope();
    }

    /// <summary>The store the admin lists and pickers read. Never write through it.</summary>
    protected IContentStore<TDto> Store { get; }

    /// <summary>The ambient write variant (the admin's language/segment), for lists that read per variant.</summary>
    protected IContentVariantScope VariantScope { get; }

    // ─── admin screens ──────────────────────────────────────────────────────

    public virtual bool IsCultureNeutral => false;
    public virtual bool SupportsPreview => false;

    public abstract string IndexViewPath { get; }
    public abstract string UpsertViewPath { get; }

    public abstract Task<object> GetIndexViewModelAsync(CancellationToken ct = default);

    /// <summary>
    /// The index view model for the admin list, which reads its filters and page (<see cref="ListPaging.FromQuery"/>)
    /// from <paramref name="query"/>. Defaults to the parameterless overload (an unpaged list).
    /// </summary>
    public virtual Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
        => GetIndexViewModelAsync(ct);

    /// <summary>
    /// The picker list: every current draft as <c>{ id, title }</c>, titled by <see cref="PickerTitle"/>. In a
    /// translation an item with no version in the selected variant is included through its fallback, its title
    /// marked "Not translated" (<see cref="VariantRowLabels.FallbackSuffix"/>).
    /// </summary>
    public virtual async Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default)
    {
        var variant = VariantScope.Current;
        var drafts = variant == ContentVariant.Default
            ? await Store.GetAllCurrentDraftsAsync(ct)
            : await Store.GetAllCurrentDraftsInChainAsync(ct);
        return drafts.Select(d => (object)new
        {
            id = d.Version.Node.Id,
            title = PickerTitle(d) + VariantRowLabels.FallbackSuffix(new ContentVariant(d.Version.Culture, d.Version.Segment), variant),
        });
    }

    /// <summary>
    /// One page of the current drafts as <c>{ id, title }</c> (newest first), titled by <see cref="PickerTitle"/> and
    /// paged in the database (MCP <c>list_content</c>).
    /// </summary>
    public virtual async Task<ContentPage<object>> GetApiListPageAsync(int skip, int take, CancellationToken ct = default)
        => (await Store.GetCurrentDraftsPageAsync(skip, take, ct)).Select(d => (object)new { id = d.Version.Node.Id, title = PickerTitle(d) });

    /// <summary>The title a picker shows for an item; the version title by default.</summary>
    protected virtual string PickerTitle(TDto item) => item.Version.Title ?? string.Empty;

    public virtual Task<IEnumerable<object>> GetApiListExcludingSubtreeAsync(Guid excludeSubtreeOf, CancellationToken ct = default)
        => GetApiListAsync(ct);

    public virtual bool HasSecondaryApiList => false;

    public virtual IReadOnlyList<string> SecondaryApiListKeys => [];

    public virtual Task<IEnumerable<object>> GetSecondaryApiListAsync(string key, CancellationToken ct = default)
        => Task.FromResult(Enumerable.Empty<object>());

    public virtual IAdminRegistryHandler? RegistryHandler => null;

    // ─── the write handler's side, unchanged ────────────────────────────────

    public string ContentType => _writes.ContentType;
    public string DisplayName => _writes.DisplayName;
    public bool IsContentType => _writes.IsContentType;
    public bool SupportsPublishing => _writes.SupportsPublishing;
    public bool UsesRecycleBin => _writes.UsesRecycleBin;
    public bool SupportsVersionHistory => _writes.SupportsVersionHistory;
    public bool DeleteRemovesItem => _writes.DeleteRemovesItem;

    public Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => _writes.GetUpsertViewModelAsync(id, query, ct);

    public object CreateEmptyUpsertViewModel() => _writes.CreateEmptyUpsertViewModel();

    public (Guid? ParentNodeId, string? ComponentKey) CreateTargetOf(object model) => _writes.CreateTargetOf(model);

    public Task<AdminSaveResult> SaveUpsertAsync(object model, CancellationToken ct = default)
        => _writes.SaveUpsertAsync(model, ct);

    public Task<bool> DeleteAsync(Guid id, CancellationToken ct = default) => _writes.DeleteAsync(id, ct);

    public Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> TryDeleteAsync(Guid id, CancellationToken ct = default)
        => _writes.TryDeleteAsync(id, ct);

    public Task<AdminSaveResult> PublishAsync(Guid nodeId, CancellationToken ct = default) => _writes.PublishAsync(nodeId, ct);

    public Task<AdminSaveResult> UnpublishAsync(Guid nodeId, CancellationToken ct = default) => _writes.UnpublishAsync(nodeId, ct);

    public Task<AdminSaveResult> ReviewAsync(Guid nodeId, ContentLifecycleAction action, string? reason = null, CancellationToken ct = default)
        => _writes.ReviewAsync(nodeId, action, reason, ct);

    public Task OpenDraftForReviewAsync(Guid nodeId, string note, CancellationToken ct = default)
        => _writes.OpenDraftForReviewAsync(nodeId, note, ct);

    public Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, CancellationToken ct = default)
        => _writes.RestoreVersionAsync(versionId, ct);

    public Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, int? expectedVersionNumber, CancellationToken ct = default)
        => _writes.RestoreVersionAsync(versionId, expectedVersionNumber, ct);

    public Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenAsync(string relationName, Guid parentNodeId, CancellationToken ct = default)
        => _writes.GetRelatedChildrenAsync(relationName, parentNodeId, ct);

    public Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenInChainAsync(string relationName, Guid parentNodeId, CancellationToken ct = default)
        => _writes.GetRelatedChildrenInChainAsync(relationName, parentNodeId, ct);

    public Task<(bool Success, string? ErrorMessage)> ReorderRelatedAsync(
        string relationName, Guid parentNodeId, IReadOnlyList<Guid> orderedNodeIds, CancellationToken ct = default)
        => _writes.ReorderRelatedAsync(relationName, parentNodeId, orderedNodeIds, ct);

    public Task<(bool Success, string? ErrorMessage)> MoveRelatedAsync(
        string relationName, Guid childNodeId, Guid targetParentNodeId, int? position, int? expectedVersionNumber,
        CancellationToken ct = default)
        => _writes.MoveRelatedAsync(relationName, childNodeId, targetParentNodeId, position, expectedVersionNumber, ct);

    public Task<AdminSaveResult> CreateVariantAsync(
        Guid nodeId, string culture, string segment, Guid? sourceVersionId = null, CancellationToken ct = default)
        => _writes.CreateVariantAsync(nodeId, culture, segment, sourceVersionId, ct);

    public Task<AdminSaveResult> DeleteVariantAsync(Guid nodeId, string culture, string segment, CancellationToken ct = default)
        => _writes.DeleteVariantAsync(nodeId, culture, segment, ct);

    public Task<IReadOnlyCollection<string>> GetDefaultOwnedFieldsAsync(Guid nodeId, Type viewModelType, CancellationToken ct = default)
        => _writes.GetDefaultOwnedFieldsAsync(nodeId, viewModelType, ct);

    public Task<IReadOnlyList<ContentVariantSummary>> GetVariantsAsync(Guid nodeId, CancellationToken ct = default)
        => _writes.GetVariantsAsync(nodeId, ct);

    public Task<VersionHistoryViewModel?> GetVersionHistoryViewModelAsync(Guid nodeId, CancellationToken ct = default)
        => _writes.GetVersionHistoryViewModelAsync(nodeId, ct);

    public Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => _writes.GetRestoreVersionViewModelAsync(historicalId, ct);

    public Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default) => _writes.DeleteVersionAsync(id, ct);

    public Task<(bool Success, string? ErrorMessage)> TryDeleteVersionAsync(Guid id, CancellationToken ct = default)
        => _writes.TryDeleteVersionAsync(id, ct);
}
