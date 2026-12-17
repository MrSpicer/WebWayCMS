using System.Reflection;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Slugs;
using WebWayCMS.Forms;
using WebWayCMS.Security;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Shared;

/// <summary>
/// Abstract base for content type models that also serve as their own IAdminCrudHandler (and as the
/// <see cref="IContentDeleter"/> for their content type).
/// Extends VersionedModel and provides sensible defaults for all versioning-related handler members.
/// </summary>
/// <remarks>
/// Every public write (save, publish, unpublish, restore, delete, version delete, reorder, move) runs through the
/// content lifecycle gate (<see cref="IContentLifecycle"/>): guards are asked first, handlers told after it
/// committed. A content type customizes a write by overriding its protected <c>…CoreAsync</c> hook, which runs
/// inside the gate.
/// </remarks>
public abstract class AdminCrudModel<TDto> : VersionedModel<TDto>, IAdminCrudHandler, IContentDeleter
    where TDto : class, IVersionedContent
{
    /// <summary>A save that sets a future publish or unpublish date, refused because the actor may not publish.</summary>
    public const string ScheduleDeniedMessage = "You need permission to publish this content to schedule it.";

    /// <summary>A save whose publication end date is not after its publication date.</summary>
    public const string EndBeforeStartMessage = "The end date must be after the publication date.";

    private readonly IChangeSetScope _changeSetScope;
    private readonly IRelationBinder _relationBinder;
    private readonly IContentDeleteService _deletes;
    private readonly IContentLifecycle _lifecycle;
    private readonly IContentVariantScope _variantScope;
    private readonly IContentRelations? _relations;
    private readonly InvariantFieldMap _invariants;
    private readonly ISiteContext? _sites;

    protected AdminCrudModel(AdminCrudServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _changeSetScope = services.ChangeSetScope;
        _relationBinder = services.RelationBinder;
        _deletes = services.Deletes;
        _lifecycle = services.Lifecycle;
        _variantScope = services.VariantScope;
        _relations = services.Relations;
        _invariants = services.Invariants;
        _sites = services.Sites;
    }

    /// <summary>The ambient write variant (the admin's language/segment), for derived models that read per variant.</summary>
    protected IContentVariantScope VariantScope => _variantScope;

    /// <summary>
    /// The variants the write variant falls back to, best first (<see cref="ContentVariantFallback"/>, over the site's
    /// enabled cultures; none known in a unit test, so straight to the default).
    /// </summary>
    protected IReadOnlyList<ContentVariant> WriteVariantFallbacks
        => ContentVariantFallback.After(_variantScope.Current, _sites?.Cultures ?? []);

    /// <summary>Ambient change-set scoping, for derived models that group several writes into one entry.</summary>
    protected IChangeSetScope ChangeSetScope => _changeSetScope;

    /// <summary>The content lifecycle gate, for derived models with write entry points of their own.</summary>
    protected IContentLifecycle Lifecycle => _lifecycle;

    /// <summary>
    /// Runs <paramref name="work"/> as <paramref name="action"/> on <paramref name="nodeId"/> of this content type
    /// through the lifecycle gate; a refusal becomes a failed <see cref="AdminSaveResult"/> with the guard's reason.
    /// </summary>
    protected Task<AdminSaveResult> RunGatedAsync(
        ContentLifecycleAction action, Guid? nodeId, Func<CancellationToken, Task<AdminSaveResult>> work, CancellationToken ct)
        => _lifecycle.RunAsync(new ContentOperation(action, ContentType, nodeId), work, reason => new AdminSaveResult(false, reason), ct);

    /// <summary>The relation validator, for derived models that save relations outside the upsert view model (config JSON).</summary>
    protected IRelationBinder RelationBinder => _relationBinder;

    /// <summary>The store backing this content type's reads and writes.</summary>
    protected abstract IContentStore<TDto> Store { get; }

    // Version history defaults: this type's key, its admin index, and the store. Override only to differ.
    protected override string VersionHistoryContentType => ContentType;
    protected override string GetVersionHistoryBackUrl(string? parentKey = null) => "/wadmin/" + ContentType;
    protected override Task<List<TDto>> GetAllVersionsAsync(Guid nodeId, CancellationToken ct) => Store.GetAllVersionsAsync(nodeId, ct);
    protected override Task<bool> DeleteVersionCoreAsync(Guid id, CancellationToken ct) => Store.DeleteVersionAsync(id, ct);

    public abstract string ContentType { get; }
    public abstract string DisplayName { get; }
    public virtual bool IsCultureNeutral => false;
    public virtual string[]? WriteRoles => null;
    public virtual bool SupportsPublishing => true;
    public virtual bool SupportsPreview => false;
    public virtual string[]? PublishRoles => WriteRoles;

    public abstract string IndexViewPath { get; }
    public abstract string UpsertViewPath { get; }

    public abstract Task<object> GetIndexViewModelAsync(CancellationToken ct = default);

    /// <summary>
    /// The index view model for the admin list, which reads its filters and page (<see cref="ListPaging.FromQuery"/>)
    /// from <paramref name="query"/>. Defaults to the parameterless overload (an unpaged list).
    /// </summary>
    public virtual Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
        => GetIndexViewModelAsync(ct);
    public abstract Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default);
    public abstract object CreateEmptyUpsertViewModel();

    /// <summary>
    /// Sanitizes any rich-text fields on <paramref name="model"/> before persisting, validates its
    /// required fields and its <c>[ContentRelation]</c> targets, then delegates to
    /// <see cref="SaveUpsertCoreAsync"/> within a change-set scope. This is the single save choke point
    /// for both the admin UI and the MCP tools, so every content type's rich-text content is sanitized
    /// on save and every write is grouped under one change set. It runs through the lifecycle gate as a
    /// <see cref="ContentLifecycleAction.Save"/> of the model's node (none for a create).
    /// </summary>
    public Task<AdminSaveResult> SaveUpsertAsync(object model, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var nodeId = model is BaseContentViewModel { NodeId: { } id } && id != Guid.Empty ? id : (Guid?)null;
        return RunGatedAsync(ContentLifecycleAction.Save, nodeId, c => SaveUpsertGatedAsync(model, c), ct);
    }

    private async Task<AdminSaveResult> SaveUpsertGatedAsync(object model, CancellationToken ct)
    {
        RichTextSanitizer.Sanitize(model);

        // The first save of a translation (or a segment variant) starts it from the default variant's current draft:
        // the store does it inside the save (ContentStore.EditDraftAsync), so a save refused below creates nothing.
        // Keep the default variant's invariant values (and refuse a containment change) before validating: a
        // translation form shows them read-only, so an omitted value must not fail its required check either.
        var variantError = await CheckVariantWriteAsync(model, ct);
        if (variantError != null)
            return variantError;

        var validation = ModelValidator.Validate(model)
                      ?? await _relationBinder.ValidateAsync(model, DisplayName, ct)
                      ?? await CheckScheduleAsync(model, ct);
        if (validation != null)
            return validation;

        using var _ = _changeSetScope.Begin(ChangeSetKind.Save, null, null);
        return await SaveUpsertCoreAsync(model, ct);
    }

    /// <summary>Starts a variant through the store (also the MCP <c>create_variant</c> and the seeder's seam).</summary>
    public async Task<AdminSaveResult> CreateVariantAsync(
        Guid nodeId, string culture, string segment, Guid? sourceVersionId = null, CancellationToken ct = default)
        => AdminSaveResult.FromWrite(
            await Store.CreateVariantAsync(nodeId, new ContentVariant(culture, segment), sourceVersionId, ct));

    /// <summary>
    /// Deletes every version of a variant (never the default, never a live one). Deleting the item's last
    /// remaining variant removes the item itself: the normal node delete takes the variant delete's place, so the
    /// containment and reference checks (and the cascade) apply instead of leaving behind a node with no version
    /// that the admin can no longer see or remove. Detecting it first means a refused check leaves everything intact.
    /// </summary>
    public async Task<AdminSaveResult> DeleteVariantAsync(
        Guid nodeId, string culture, string segment, CancellationToken ct = default)
    {
        var variant = new ContentVariant(culture, segment);
        if (variant == ContentVariant.Default)
            return new AdminSaveResult(false, ContentStore<TDto>.DefaultVariantDeleteMessage);

        var versions = await Store.GetAllVersionsAsync(nodeId, ct);
        var inVariant = versions
            .Where(v => new ContentVariant(v.Version.Culture, v.Version.Segment) == variant)
            .ToList();
        if (inVariant.Count == 0)
            return new AdminSaveResult(false, ContentStore<TDto>.VariantNotFoundMessage);
        if (inVariant.Any(v => v.Version.State == ContentVersionState.Published))
            return new AdminSaveResult(false, ContentStore<TDto>.LiveVariantDeleteMessage);

        if (inVariant.Count == versions.Count)
        {
            var deleted = await TryDeleteAsync(nodeId, ct);
            return deleted.Success
                ? new AdminSaveResult(true, IAdminCrudHandler.LastVariantDeletedMessage
                    + (deleted.DeletedDescendants > 0
                        ? $" {deleted.DeletedDescendants} item(s) it contained were deleted with it."
                        : string.Empty))
                : new AdminSaveResult(false, deleted.ErrorMessage);
        }

        var result = await Store.DeleteVariantAsync(nodeId, variant, ct);
        if (!result.Success)
            return new AdminSaveResult(false, result.ErrorMessage ?? ContentStore<TDto>.VariantDeleteFailedMessage);

        await OnVariantDeletedAsync(nodeId, variant, ct);
        return new AdminSaveResult(true);
    }

    /// <summary>
    /// Runs after a variant was deleted, for a type whose content reaches past its own node (a page's zone items):
    /// nothing by default.
    /// </summary>
    protected virtual Task OnVariantDeletedAsync(Guid nodeId, ContentVariant variant, CancellationToken ct) => Task.CompletedTask;

    /// <summary>The item's variants (default first), grouped from every version the node has.</summary>
    public async Task<IReadOnlyList<ContentVariantSummary>> GetVariantsAsync(Guid nodeId, CancellationToken ct = default)
    {
        var versions = await Store.GetAllVersionsAsync(nodeId, ct);
        return versions
            .GroupBy(v => new ContentVariant(v.Version.Culture, v.Version.Segment))
            .Select(group =>
            {
                var current = group.FirstOrDefault(v => v.Version.IsCurrentDraft)?.Version;
                return new ContentVariantSummary(
                    group.Key.Culture,
                    group.Key.Segment,
                    group.Any(v => v.Version.State == ContentVersionState.Published),
                    current?.State == ContentVersionState.Draft,
                    current?.VersionNumber);
            })
            .OrderByDescending(v => v.IsDefault)
            .ThenBy(v => v.Culture, StringComparer.OrdinalIgnoreCase)
            .ThenBy(v => v.Segment, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The publication end date must come after the publication date. Setting a schedule lets the CMS publish (or
    /// unpublish) later, so a save that sets or changes the publication
    /// date or end date to a future time needs the right to publish this content now (the gate's answer for a
    /// <see cref="ContentLifecycleAction.Publish"/>). A past date is a display date and is never checked; neither is
    /// an unchanged one. The scheduler checks again, as the user who set the date, when it fires.
    /// </summary>
    private async Task<AdminSaveResult?> CheckScheduleAsync(object model, CancellationToken ct)
    {
        if (model is not BaseContentViewModel content)
            return null;

        if (content.PublicationEndDate <= content.PublicationDate)
            return new AdminSaveResult(false, EndBeforeStartMessage, nameof(BaseContentViewModel.PublicationEndDate));

        var now = DateTime.UtcNow;
        var start = content.PublicationDate;
        var end = content.PublicationEndDate;
        if (!(start > now) && !(end > now))
            return null;

        var nodeId = content.NodeId is { } id && id != Guid.Empty ? id : (Guid?)null;
        var current = nodeId.HasValue ? (await Store.GetCurrentDraftAsync(nodeId.Value, ct))?.Version : null;
        var field = start > now && start != current?.PublishStartUtc ? nameof(BaseContentViewModel.PublicationDate)
                  : end > now && end != current?.PublishEndUtc ? nameof(BaseContentViewModel.PublicationEndDate)
                  : null;
        if (field == null)
            return null;

        var decision = await _lifecycle.AuthorizeAsync(new ContentOperation(ContentLifecycleAction.Publish, ContentType, nodeId), ct);
        return decision.Allowed ? null : new AdminSaveResult(false, ScheduleDeniedMessage, field);
    }

    public async Task<IReadOnlyCollection<string>> GetDefaultOwnedFieldsAsync(
        Guid nodeId, Type viewModelType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(viewModelType);
        if (_variantScope.Current == ContentVariant.Default || nodeId == Guid.Empty)
            return [];

        TDto? fallback;
        using (_variantScope.Use(ContentVariant.Default))
            fallback = await Store.GetCurrentDraftAsync(nodeId, ct);
        if (fallback == null)
            return [];

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in _invariants.MembersOf(typeof(TDto)))
        {
            if (viewModelType.GetProperty(member.Name, BindingFlags.Public | BindingFlags.Instance) is { CanWrite: true })
                names.Add(member.Name);
        }
        foreach (var containment in RelationProperties.Describe(viewModelType)
                     .Where(r => r.Attribute.Kind == ContentRelationKind.Containment && r.Name != ZoneRelations.Zone))
            names.Add(containment.Name);
        return names;
    }

    /// <summary>
    /// Whether another item already uses <paramref name="slug"/> in a culture's URL space. Slugs vary per culture and
    /// are unique per culture: in culture C an item answers to its C slug when it is translated, else to its default
    /// slug (the fallback a C visitor reads). A save in C is checked in C; a save in the default language is checked in
    /// the default culture and in every enabled culture the item is not translated in (there its default slug is its
    /// URL). <paramref name="candidates"/> lists the items to compare with (e.g. a page's siblings); it is run in each
    /// variant's write scope, so it returns that variant's current drafts.
    /// </summary>
    protected async Task<bool> IsSlugTakenAsync(
        Func<CancellationToken, Task<List<TDto>>> candidates, string slug, Guid? excludeNodeId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var normalized = NormalizedSlug(slug);
        var write = _variantScope.Current;
        IReadOnlyList<string> cultures = write.Culture.Length > 0
            ? [write.Culture]
            : [string.Empty, .. (_sites?.Cultures ?? []).Where(c => !c.IsDefault).Select(c => c.Culture)];

        List<TDto>? defaults = null;
        foreach (var culture in cultures)
        {
            defaults ??= await DraftsInAsync(ContentVariant.Default, candidates, ct);
            var byNode = defaults.ToDictionary(e => e.Version.Node.Id, e => NormalizedSlug(e.Version.Slug));
            if (culture.Length > 0)
            {
                var variant = new ContentVariant(culture, string.Empty);
                var own = await DraftsInAsync(variant, candidates, ct);
                foreach (var item in own)
                    byNode[item.Version.Node.Id] = NormalizedSlug(item.Version.Slug);

                // A default-language save leaves the item's own URL in a culture it is translated in alone.
                if (write == ContentVariant.Default && excludeNodeId is { } saved && await HasDraftInAsync(variant, saved, ct))
                    continue;

                // A candidate translated in this culture answers to its translated slug only, even when the
                // candidate query (filtered by slug) did not return its translation.
                var ownIds = own.Select(o => o.Version.Node.Id).ToHashSet();
                var defaultOnly = byNode.Where(e => e.Value == normalized && e.Key != excludeNodeId && !ownIds.Contains(e.Key)).Select(e => e.Key).ToList();
                foreach (var id in defaultOnly)
                {
                    if (await HasDraftInAsync(variant, id, ct))
                        byNode.Remove(id);
                }
            }

            if (byNode.Any(e => e.Key != excludeNodeId && e.Value == normalized))
                return true;
        }

        return false;
    }

    private static string NormalizedSlug(string? slug)
        => SlugNormalizer.Normalize(System.Net.WebUtility.UrlDecode(slug));

    private async Task<List<TDto>> DraftsInAsync(
        ContentVariant variant, Func<CancellationToken, Task<List<TDto>>> candidates, CancellationToken ct)
    {
        using (_variantScope.Use(variant))
            return await candidates(ct);
    }

    private async Task<bool> HasDraftInAsync(ContentVariant variant, Guid nodeId, CancellationToken ct)
    {
        using (_variantScope.Use(variant))
            return await Store.GetCurrentDraftAsync(nodeId, ct) != null;
    }

    /// <summary>
    /// In a non-default variant, the default variant owns the invariant members and the containment (except the zone
    /// placement). The form reads the default's values (the store overlays them), so a save keeps them; a save that
    /// tries to change a containment is refused with a field error. A variant-only node has no default version, so
    /// its own values stand.
    /// </summary>
    private async Task<AdminSaveResult?> CheckVariantWriteAsync(object model, CancellationToken ct)
    {
        if (_variantScope.Current == ContentVariant.Default
            || model is not BaseContentViewModel { NodeId: { } nodeId }
            || nodeId == Guid.Empty)
            return null;

        TDto? fallback;
        using (_variantScope.Use(ContentVariant.Default))
            fallback = await Store.GetCurrentDraftAsync(nodeId, ct);
        if (fallback == null)
            return null;

        _invariants.CopyToView(fallback, model);

        if (_relations == null)
            return null;

        foreach (var containment in RelationProperties.Describe(model.GetType())
                     .Where(r => r.Attribute.Kind == ContentRelationKind.Containment
                              && r.Name != ZoneRelations.Zone))
        {
            var incoming = RelationProperties.Read(model)
                .Where(v => v.Name == containment.Name)
                .Select(v => v.TargetNodeId)
                .ToList();

            IReadOnlyList<Guid> current;
            using (_variantScope.Use(ContentVariant.Default))
                current = await _relations.GetCurrentDraftTargetsAsync(nodeId, containment.Name, ct);

            // Compared as sets: a many-valued containment's form order is not stored (a row's ordinal is its place
            // among the parent's children), and Read already drops empty and duplicate ids.
            if (!incoming.ToHashSet().SetEquals(current))
                return new AdminSaveResult(false, "Edit this in the default language.", containment.Name);
        }

        return null;
    }

    /// <summary>Persists the (already sanitized) upsert view model. Implemented per content type.</summary>
    protected abstract Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default);

    /// <summary>Deletes the item and everything its relations take with it (see <see cref="TryDeleteAsync"/>).</summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
        => (await TryDeleteAsync(id, ct)).Success;

    /// <summary>Deletes the item through the lifecycle gate (see <see cref="TryDeleteCoreAsync"/>).</summary>
    public Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> TryDeleteAsync(Guid id, CancellationToken ct = default)
        => _lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Delete, ContentType, id),
            c => TryDeleteCoreAsync(id, c),
            reason => (false, (string?)reason, 0), ct);

    /// <summary>
    /// Deletes the item through the relation engine: its containment descendants and owned targets go
    /// with it in one transaction, and a reference to it from elsewhere blocks the delete or is removed,
    /// per the referrer's declaration. The item itself is deleted by <see cref="DeleteSelfAsync"/>.
    /// </summary>
    protected virtual Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> TryDeleteCoreAsync(Guid id, CancellationToken ct = default)
        => _deletes.DeleteAsync(id, DeleteSelfAsync, ct);

    /// <summary>
    /// Hard-deletes this one item (and anything only it owns outside the relation engine). The default
    /// deletes the node from <see cref="Store"/>.
    /// </summary>
    protected virtual Task<bool> DeleteSelfAsync(Guid id, CancellationToken ct = default)
        => Store.DeleteAsync(id, softDelete: false, ct);

    string IContentDeleter.ContentTypeKey => ContentType;

    Task<bool> IContentDeleter.DeleteSelfAsync(Guid nodeId, CancellationToken ct) => DeleteSelfAsync(nodeId, ct);

    /// <summary>
    /// The picker list: every current draft as <c>{ id, title }</c>, titled by <see cref="PickerTitle"/>. In a
    /// translation an item with no version in the selected variant is included through its fallback, its title
    /// marked "Not translated" (<see cref="VariantRowLabels.FallbackSuffix"/>).
    /// </summary>
    public virtual async Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default)
    {
        var variant = _variantScope.Current;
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

    /// <summary>The children placed under <paramref name="parentNodeId"/> by this type's containment <paramref name="relationName"/>.</summary>
    public virtual async Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenAsync(
        string relationName, Guid parentNodeId, CancellationToken ct = default)
    {
        if (DeclaredContainment(relationName) == null)
            return [];

        var children = await Store.FindCurrentDraftsRelatedAsync(relationName, parentNodeId, ct);
        return children
            .Select(c => new RelatedChild(
                c.Version.Node.Id, c.Version.Title, c.Version.State, c.Version.OrdinalOf(relationName),
                c.Version.Culture, c.Version.Segment))
            .ToList();
    }

    /// <summary>
    /// <see cref="GetRelatedChildrenAsync"/> along the ambient write variant's fallback chain: a child with no
    /// version in the selected variant is shown through its fallback, marked by the variant the shown draft
    /// belongs to (the children panel). The default variant keeps the plain read.
    /// </summary>
    public virtual async Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenInChainAsync(
        string relationName, Guid parentNodeId, CancellationToken ct = default)
    {
        if (DeclaredContainment(relationName) == null)
            return [];

        var children = _variantScope.Current == ContentVariant.Default
            ? await Store.FindCurrentDraftsRelatedAsync(relationName, parentNodeId, ct)
            : await Store.FindCurrentDraftsRelatedInChainAsync(relationName, parentNodeId, ct);
        return children
            .Select(c => new RelatedChild(
                c.Version.Node.Id, c.Version.Title, c.Version.State, c.Version.OrdinalOf(relationName),
                c.Version.Culture, c.Version.Segment))
            .ToList();
    }

    /// <summary>
    /// Reorders an ordered containment's children through the lifecycle gate (a
    /// <see cref="ContentLifecycleAction.Reorder"/> of this type's children under <paramref name="parentNodeId"/>).
    /// </summary>
    public Task<(bool Success, string? ErrorMessage)> ReorderRelatedAsync(
        string relationName, Guid parentNodeId, IReadOnlyList<Guid> orderedNodeIds, CancellationToken ct = default)
        => _lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Reorder, ContentType, parentNodeId),
            c => ReorderRelatedCoreAsync(relationName, parentNodeId, orderedNodeIds, c),
            reason => (false, (string?)reason), ct);

    /// <summary>
    /// Reorders an ordered containment's children: each child whose position changed is saved as a new
    /// draft with its new ordinal ("Position changed"), checked against the version it was read at.
    /// </summary>
    protected virtual async Task<(bool Success, string? ErrorMessage)> ReorderRelatedCoreAsync(
        string relationName, Guid parentNodeId, IReadOnlyList<Guid> orderedNodeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(orderedNodeIds);
        if (DeclaredContainment(relationName) is not { Attribute.Ordered: true })
            return (false, IAdminCrudHandler.ReorderNotSupportedMessage);
        if (_variantScope.Current != ContentVariant.Default)
            return (false, ReorderDefaultVariantMessage);

        var children = (await Store.FindCurrentDraftsRelatedAsync(relationName, parentNodeId, ct))
            .ToDictionary(c => c.Version.Node.Id);
        if (orderedNodeIds.Count != children.Count
            || orderedNodeIds.Distinct().Count() != children.Count
            || !orderedNodeIds.All(children.ContainsKey))
            return (false, ReorderSetMessage);

        using var scope = _changeSetScope.Begin(ChangeSetKind.Save, parentNodeId, null);
        using var note = _changeSetScope.UseChangeNote("Position changed");
        for (var position = 0; position < orderedNodeIds.Count; position++)
        {
            var child = children[orderedNodeIds[position]];
            if (child.Version.OrdinalOf(relationName) == position)
                continue;

            child.Version.SetRelation(relationName, parentNodeId, RelationKind.Containment,
                child.Version.QualifierOf(relationName) ?? string.Empty, position);
            var saved = await Store.SaveDraftAsync(child, child.Version.VersionNumber, ct);
            if (!saved.Success)
                return (false, saved.ErrorMessage);
        }
        return (true, null);
    }

    /// <summary>Moves a child under another parent through the lifecycle gate (see <see cref="MoveRelatedCoreAsync"/>).</summary>
    public Task<(bool Success, string? ErrorMessage)> MoveRelatedAsync(
        string relationName, Guid childNodeId, Guid targetParentNodeId, int? position, int? expectedVersionNumber,
        CancellationToken ct = default)
        => _lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Move, ContentType, childNodeId),
            c => MoveRelatedCoreAsync(relationName, childNodeId, targetParentNodeId, position, expectedVersionNumber, c),
            reason => (false, (string?)reason), ct);

    /// <summary>
    /// Moves a child by saving its upsert view model with the containment pointing at the new parent (so
    /// validation, the cycle guard and the mapper all apply), then, for an ordered relation, puts it at
    /// <paramref name="position"/> among its new siblings.
    /// </summary>
    protected virtual async Task<(bool Success, string? ErrorMessage)> MoveRelatedCoreAsync(
        string relationName, Guid childNodeId, Guid targetParentNodeId, int? position, int? expectedVersionNumber,
        CancellationToken ct = default)
    {
        var declared = DeclaredContainment(relationName);
        if (declared == null)
            return (false, IAdminCrudHandler.MoveNotSupportedMessage);

        var model = await GetUpsertViewModelAsync(childNodeId, EmptyQuery, ct);
        if (model == null)
            return (false, $"No {DisplayName.ToLowerInvariant()} found with id '{childNodeId}'.");
        if (expectedVersionNumber.HasValue
            && model is BaseContentViewModel { ExpectedVersionNumber: { } current }
            && current != expectedVersionNumber.Value)
            return (false, ContentStore<TDto>.StaleVersionMessage);

        RelationProperties.Write(model, RelationProperties.Read(model)
            .Where(v => v.Name != relationName)
            .Append(new RelationValue(relationName, targetParentNodeId, 0, string.Empty)));
        AdminSaveResult saved;
        using (_changeSetScope.UseChangeNote("Moved"))
            saved = await SaveUpsertAsync(model, ct);
        if (!saved.Success)
            return (false, saved.ErrorMessage);

        if (!declared.Attribute.Ordered || position == null)
            return (true, null);

        var siblings = (await GetRelatedChildrenAsync(relationName, targetParentNodeId, ct))
            .Select(c => c.Id)
            .Where(id => id != childNodeId)
            .ToList();
        siblings.Insert(Math.Clamp(position.Value, 0, siblings.Count), childNodeId);
        return await ReorderRelatedAsync(relationName, targetParentNodeId, siblings, ct);
    }

    private static readonly IQueryCollection EmptyQuery = new QueryCollection();

    /// <summary><see cref="ReorderRelatedAsync"/>'s error when the order is not the parent's children, each once.</summary>
    public const string ReorderSetMessage = "The new order must list every child exactly once.";

    /// <summary><see cref="ReorderRelatedAsync"/>'s error outside the default language, which owns containment order.</summary>
    public const string ReorderDefaultVariantMessage = "Reordering is only available in the default language.";

    /// <summary>This type's containment <paramref name="relationName"/>, if its upsert view model declares one.</summary>
    private RelationPropertyInfo? DeclaredContainment(string relationName)
        => RelationProperties.Describe(CreateEmptyUpsertViewModel().GetType())
            .FirstOrDefault(r => r.Name == relationName && r.Attribute.Kind == ContentRelationKind.Containment);

    public virtual IAdminRegistryHandler? RegistryHandler => null;

    public virtual bool SupportsVersionHistory => true;

    public virtual Task<VersionHistoryViewModel?> GetVersionHistoryViewModelAsync(Guid nodeId, CancellationToken ct = default)
        => BuildVersionHistoryAsync(nodeId, ct: ct);

    public virtual Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => Task.FromResult<object?>(null);

    /// <summary>
    /// The upsert view model for <paramref name="id"/>: a new <typeparamref name="TViewModel"/> when the id is
    /// null or empty, the mapped current draft when it exists, else null.
    /// </summary>
    protected async Task<TViewModel?> LoadUpsertAsync<TViewModel>(Guid? id, Func<TDto, TViewModel> map, CancellationToken ct = default)
        where TViewModel : class, new()
    {
        if (id is not { } nodeId || nodeId == Guid.Empty)
            return new TViewModel();

        var draft = await Store.GetCurrentDraftAsync(nodeId, ct);
        return draft == null ? null : map(draft);
    }

    /// <summary>
    /// A restore-edit form: the historical version mapped to its upsert view model, carrying the current draft's
    /// version number as <see cref="BaseContentViewModel.ExpectedVersionNumber"/>. Null when either is missing.
    /// </summary>
    protected async Task<object?> MapRestoreAsync<TViewModel>(Guid historicalId, Func<TDto, TViewModel> map, CancellationToken ct = default)
        where TViewModel : BaseContentViewModel
    {
        var loaded = await LoadRestoreVersionAsync(historicalId, ct);
        if (loaded == null) return null;
        var vm = map(loaded.Value.Historical);
        vm.ExpectedVersionNumber = loaded.Value.CurrentVersionNumber;
        return vm;
    }

    /// <summary>
    /// Saves <paramref name="dto"/> as a new draft against <paramref name="model"/>'s expected version and writes
    /// the node id back to the model. A failure without a store message reports <paramref name="failureMessage"/>.
    /// </summary>
    protected async Task<AdminSaveResult> SaveDraftAsync(TDto dto, BaseContentViewModel model, string failureMessage, CancellationToken ct = default)
    {
        var result = await Store.SaveDraftAsync(dto, model.ExpectedVersionNumber, ct);
        if (!result.Success)
            return new AdminSaveResult(false, result.ErrorMessage ?? failureMessage);
        model.NodeId = result.NodeId;
        return new AdminSaveResult(true, NodeId: result.NodeId);
    }

    /// <summary>
    /// Loads a historical version together with the current draft's version number, so a restore-edit
    /// form always carries the <see cref="BaseContentViewModel.ExpectedVersionNumber"/> of the *current*
    /// draft rather than the historical row. Returns null when either is missing.
    /// </summary>
    protected async Task<(TDto Historical, int CurrentVersionNumber)?> LoadRestoreVersionAsync(
        Guid historicalId, CancellationToken ct = default)
    {
        var historical = await Store.GetVersionAsync(historicalId, ct);
        if (historical == null) return null;

        var current = await Store.GetCurrentDraftAsync(historical.Version.Node.Id, ct);
        if (current == null) return null;

        return (historical, current.Version.VersionNumber);
    }

    /// <summary>Publishes the item through the lifecycle gate (see <see cref="PublishCoreAsync"/>).</summary>
    /// <remarks>
    /// A current draft waiting on its scheduled publication date is not published now: the answer is a success
    /// whose message says when it goes live (the scheduler publishes it then). Clear the date to publish at once.
    /// </remarks>
    public Task<AdminSaveResult> PublishAsync(Guid nodeId, CancellationToken ct = default)
        => RunGatedAsync(ContentLifecycleAction.Publish, nodeId, async c =>
        {
            var draft = (await Store.GetCurrentDraftAsync(nodeId, c))?.Version;
            return draft != null && ContentScheduleQueries.IsPendingStart(draft, DateTime.UtcNow)
                ? new AdminSaveResult(true, ContentScheduleQueries.ScheduledPublishMessage(draft.PublishStartUtc!.Value), NodeId: nodeId)
                : await PublishCoreAsync(nodeId, c);
        }, ct);

    /// <summary>Puts the item's current draft live; runs inside the gate.</summary>
    protected virtual async Task<AdminSaveResult> PublishCoreAsync(Guid nodeId, CancellationToken ct = default)
        => AdminSaveResult.FromWrite(await Store.PublishAsync(nodeId, ct));

    /// <summary>Unpublishes the item through the lifecycle gate (see <see cref="UnpublishCoreAsync"/>).</summary>
    public Task<AdminSaveResult> UnpublishAsync(Guid nodeId, CancellationToken ct = default)
        => RunGatedAsync(ContentLifecycleAction.Unpublish, nodeId, c => UnpublishCoreAsync(nodeId, c), ct);

    /// <summary>Takes the item off the live site; runs inside the gate.</summary>
    protected virtual async Task<AdminSaveResult> UnpublishCoreAsync(Guid nodeId, CancellationToken ct = default)
        => AdminSaveResult.FromWrite(await Store.UnpublishAsync(nodeId, ct));

    /// <summary>Restores a version through the lifecycle gate (see <see cref="RestoreVersionCoreAsync"/>).</summary>
    public Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, CancellationToken ct = default)
        => RestoreVersionAsync(versionId, null, ct);

    /// <summary>
    /// The restore through the lifecycle gate, refused with the stale-version message when the current draft moved
    /// past <paramref name="expectedVersionNumber"/>. The check compares within the restored version's own variant
    /// (the store's restore rule): a caller in another language (MCP without a culture, a stale tab) must neither be
    /// refused by that language's newer draft nor silently overwrite it.
    /// </summary>
    public async Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, int? expectedVersionNumber, CancellationToken ct = default)
    {
        var historical = await Store.GetVersionAsync(versionId, ct);
        return await RunGatedAsync(ContentLifecycleAction.Restore, historical?.Version.NodeId, async c =>
        {
            if (expectedVersionNumber.HasValue)
            {
                if (historical == null)
                    return new AdminSaveResult(false, IAdminCrudHandler.VersionNotFoundMessage);
                int? currentNumber;
                using (_variantScope.Use(new ContentVariant(historical.Version.Culture, historical.Version.Segment)))
                    currentNumber = (await Store.GetCurrentDraftAsync(historical.Version.NodeId, c))?.Version.VersionNumber;
                if (currentNumber != expectedVersionNumber.Value)
                    return new AdminSaveResult(false, ContentStore<TDto>.StaleVersionMessage);
            }
            return await RestoreVersionCoreAsync(versionId, c);
        }, ct);
    }

    /// <summary>Makes the version the new current draft; runs inside the gate.</summary>
    protected virtual async Task<AdminSaveResult> RestoreVersionCoreAsync(Guid versionId, CancellationToken ct = default)
        => AdminSaveResult.FromWrite(await Store.RestoreAsync(versionId, ct));

    /// <summary><see cref="TryDeleteVersionAsync"/>, reporting only whether the version was deleted.</summary>
    public async Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default)
        => (await TryDeleteVersionAsync(id, ct)).Success;

    /// <summary>Deletes one historical version through the lifecycle gate (see <see cref="TryDeleteVersionCoreAsync"/>).</summary>
    public async Task<(bool Success, string? ErrorMessage)> TryDeleteVersionAsync(Guid id, CancellationToken ct = default)
    {
        var version = await Store.GetVersionAsync(id, ct);
        return await _lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.DeleteVersion, ContentType, version?.Version.NodeId),
            c => TryDeleteVersionCoreAsync(id, c),
            reason => (false, (string?)reason), ct);
    }

    /// <summary>Deletes one historical version (<see cref="VersionedModel{TDto}.DeleteVersionCoreAsync"/>); runs inside the gate.</summary>
    protected virtual async Task<(bool Success, string? ErrorMessage)> TryDeleteVersionCoreAsync(Guid id, CancellationToken ct = default)
        => await DeleteVersionCoreAsync(id, ct) ? (true, null) : (false, IAdminCrudHandler.VersionNotDeletedMessage);
}
