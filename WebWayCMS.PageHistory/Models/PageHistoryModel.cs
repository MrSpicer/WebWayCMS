using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.ContentZone;

namespace WebWayCMS.Models.PageHistory;

/// <inheritdoc cref="IPageHistoryModel"/>
public sealed class PageHistoryModel : IPageHistoryModel
{
    /// <summary>Shown for a zone that no longer exists.</summary>
    public const string MissingZoneName = "(removed zone)";

    private readonly IPageHistoryService _history;
    private readonly IContentStore<PageDTO> _pageStore;
    private readonly IContentStore<ContentZoneDTO> _zoneStore;
    private readonly IWidgetRegistry _registry;
    private readonly IPageSetService _pageSets;
    private readonly IContentStore<PageLayoutDTO>? _layoutStore;
    private readonly IContentVariantScope? _variantScope;
    private readonly IUserAdminService? _users;

    public PageHistoryModel(
        IPageHistoryService history,
        IContentStore<PageDTO> pageStore,
        IContentStore<ContentZoneDTO> zoneStore,
        IWidgetRegistry registry,
        IPageSetService pageSets,
        IContentStore<PageLayoutDTO>? layoutStore = null,
        IContentVariantScope? variantScope = null,
        IUserAdminService? users = null)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _pageStore = pageStore ?? throw new ArgumentNullException(nameof(pageStore));
        _zoneStore = zoneStore ?? throw new ArgumentNullException(nameof(zoneStore));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _pageSets = pageSets ?? throw new ArgumentNullException(nameof(pageSets));
        // Optional: without it only pages have a history here.
        _layoutStore = layoutStore;
        _variantScope = variantScope;
        _users = users;
    }

    public async Task<PageHistoryIndexViewModel?> GetIndexAsync(
        Guid pageNodeId, int skip = 0, int take = IPageHistoryService.DefaultPageSize, CancellationToken ct = default)
    {
        var page = await GetRootAsync(pageNodeId, ct);
        if (page == null)
            return null;

        skip = Math.Max(skip, 0);
        take = Math.Clamp(take, 1, IPageHistoryService.MaxPageSize);

        // The service returns one entry past the page (when there is one) so the last row shown still has
        // its predecessor to diff against; that extra entry is never shown itself.
        var (entries, total) = await _history.ListPageAsync(pageNodeId, skip, take, ct);
        var summaries = entries
            .Take(take)
            .Select((entry, i) => Summarize(entry, i + 1 < entries.Count ? entries[i + 1] : null, isLatest: skip == 0 && i == 0))
            .ToList();
        await FillAuthorNamesAsync(summaries, ct);
        return new PageHistoryIndexViewModel
        {
            PageNodeId = pageNodeId,
            PageTitle = page.Value.Title,
            IsLayout = page.Value.IsLayout,
            Skip = skip,
            Take = take,
            TotalCount = total,
            Entries = summaries
        };
    }

    public async Task<PageHistoryEntryViewModel?> GetEntryAsync(Guid pageNodeId, Guid entryId, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(pageNodeId, entryId, ct);
        if (loaded == null)
            return null;

        var (page, entry, state) = loaded.Value;
        var previous = await _history.GetPreviousAsync(entry, ct);
        var previousState = previous == null ? null : await _history.GetSnapshotStateAsync(previous.Id, ct);
        var diff = PageSetComparer.Compare(previousState, state);
        var latestId = await _history.GetLatestIdAsync(pageNodeId, ct);
        var summary = Summarize(entry, previous, isLatest: latestId == entry.Id);
        await FillAuthorNamesAsync([summary], ct);

        return new PageHistoryEntryViewModel
        {
            PageNodeId = pageNodeId,
            PageTitle = page.Title,
            IsLayout = page.IsLayout,
            Entry = summary,
            CapturedPageTitle = state.Page.Version.Title,
            PageChanged = diff.PageChanged,
            PreviousEntryId = previous?.Id,
            Items = await ToRowsAsync(diff, ct)
        };
    }

    public async Task<PageHistoryCompareViewModel?> GetCompareAsync(Guid pageNodeId, Guid entryId, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(pageNodeId, entryId, ct);
        if (loaded == null)
            return null;

        var (page, entry, state) = loaded.Value;
        var current = await _pageSets.GetCurrentStateAsync(pageNodeId, ct);
        if (current == null)
            return null;

        var diff = PageSetComparer.Compare(state, current);
        var latestId = await _history.GetLatestIdAsync(pageNodeId, ct);

        return new PageHistoryCompareViewModel
        {
            PageNodeId = pageNodeId,
            PageTitle = page.Title,
            IsLayout = page.IsLayout,
            Entry = Summarize(entry, await _history.GetPreviousAsync(entry, ct), isLatest: latestId == entry.Id),
            CapturedPageTitle = state.Page.Version.Title,
            PageChanged = diff.PageChanged,
            Items = await ToRowsAsync(diff, ct),
            StateToken = PageSetEquality.StateToken(current.Page, current.Items)
        };
    }

    public async Task<(bool Success, string? ErrorMessage)> RevertAsync(Guid pageNodeId, Guid entryId, string stateToken, CancellationToken ct = default)
    {
        var entry = await _history.GetAsync(entryId, ct);
        if (entry == null || entry.PageNodeId != pageNodeId)
            return (false, IPageHistoryService.NotFoundMessage);

        // The revert's metadata callback is synchronous, so the registrations are loaded once, up front.
        var widgets = new Dictionary<string, WidgetRegistrationInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var widget in await _registry.GetAllComponentsAsync(ct))
            widgets[widget.Name] = widget;
        return await _history.RevertAsync(entryId, stateToken,
            (component, historical, current) => WidgetMetadataJson.Restorable(historical, widgets.GetValueOrDefault(component), current), ct);
    }

    public async Task<bool> DeleteAsync(Guid pageNodeId, Guid entryId, CancellationToken ct = default)
    {
        var entry = await _history.GetAsync(entryId, ct);
        return entry != null && entry.PageNodeId == pageNodeId && await _history.DeleteAsync(entryId, ct);
    }

    // ─── helpers ──────────────────────────────────────────────────────────────

    private async Task<((string Title, bool IsLayout) Page, PageSetSnapshot Entry, PageSetState State)?> LoadAsync(Guid pageNodeId, Guid entryId, CancellationToken ct)
    {
        var page = await GetRootAsync(pageNodeId, ct);
        var entry = await _history.GetAsync(entryId, ct);
        if (page == null || entry == null || entry.PageNodeId != pageNodeId)
            return null;

        // A captured version that no longer exists (a broken invariant) reads as a missing entry, not a crash.
        var state = await _history.GetSnapshotStateAsync(entryId, ct);
        return state == null ? null : (page.Value, entry, state);
    }

    /// <summary>The history's root (a page, else a page layout): its current draft's title. Null when neither exists.</summary>
    private async Task<(string Title, bool IsLayout)?> GetRootAsync(Guid nodeId, CancellationToken ct)
    {
        if (await _pageStore.GetCurrentDraftAsync(nodeId, ct) is { } page)
            return (page.Version.Title, false);
        if (_layoutStore != null && await _layoutStore.GetCurrentDraftAsync(nodeId, ct) is { } layout)
            return (layout.Version.Title, true);
        return null;
    }

    /// <summary>Fills each entry's author name; an id no user has stays null (the view shows "Deleted user").</summary>
    private async Task FillAuthorNamesAsync(IReadOnlyList<PageHistoryEntrySummary> entries, CancellationToken ct)
    {
        if (_users == null)
            return;
        var ids = entries.Where(e => e.CreatedBy.HasValue).Select(e => e.CreatedBy!.Value.ToString()).Distinct().ToList();
        if (ids.Count == 0)
            return;
        var names = await _users.GetDisplayNamesAsync(ids, ct);
        foreach (var entry in entries.Where(e => e.CreatedBy.HasValue))
            entry.CreatedByName = names.GetValueOrDefault(entry.CreatedBy!.Value.ToString());
    }

    /// <summary>
    /// Counts from the stored rows (cheap, no content loads): a widget in a different zone or position is
    /// moved, one at a different version in the same place is updated. The detail view compares content.
    /// </summary>
    private static PageHistoryEntrySummary Summarize(PageSetSnapshot entry, PageSetSnapshot? previous, bool isLatest)
    {
        var before = (previous?.Items ?? []).ToDictionary(i => i.ItemNodeId);
        var after = entry.Items.ToDictionary(i => i.ItemNodeId);
        var kept = after.Values.Where(i => before.ContainsKey(i.ItemNodeId)).ToList();
        bool SamePlace(PageSetSnapshotItem i) => before[i.ItemNodeId].ZoneNodeId == i.ZoneNodeId && before[i.ItemNodeId].Ordinal == i.Ordinal;
        return new PageHistoryEntrySummary
        {
            Id = entry.Id,
            CreatedUtc = entry.CreatedUtc,
            CreatedBy = entry.CreatedBy,
            ItemCount = entry.ItemCount,
            Kind = entry.Kind,
            Note = entry.Note,
            Added = after.Keys.Count(k => !before.ContainsKey(k)),
            Removed = before.Keys.Count(k => !after.ContainsKey(k)),
            Moved = kept.Count(i => !SamePlace(i)),
            Updated = kept.Count(i => SamePlace(i) && before[i.ItemNodeId].ItemVersionId != i.ItemVersionId),
            PageUpdated = previous != null && previous.PageVersionId != entry.PageVersionId,
            IsLatest = isLatest
        };
    }

    private async Task<List<PageHistoryItemRow>> ToRowsAsync(PageSetDiff diff, CancellationToken ct)
    {
        var zoneNames = new Dictionary<Guid, string>();
        // Zones are default-variant content; the selected language only varies the items.
        using (_variantScope?.Use(ContentVariant.Default))
        {
            foreach (var zoneId in diff.Items.Select(d => d.Item.ContentZoneNodeId).Distinct())
            {
                var zone = await _zoneStore.GetCurrentDraftAsync(zoneId, ct);
                zoneNames[zoneId] = zone?.Name ?? MissingZoneName;
            }
        }

        return diff.Items
            .Select(d => new PageHistoryItemRow
            {
                ItemNodeId = d.Item.Version.NodeId,
                ZoneNodeId = d.Item.ContentZoneNodeId,
                ZoneName = zoneNames[d.Item.ContentZoneNodeId],
                ComponentName = d.Item.ComponentName,
                Label = WidgetMetadataJson.Parse(d.Item.MetadataJson).AdminLabel is { Length: > 0 } label ? label : d.Item.ComponentName,
                Ordinal = d.Item.Ordinal,
                VersionNumber = d.Item.Version.VersionNumber,
                Change = d.Change
            })
            .OrderBy(r => r.ZoneName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ZoneNodeId)
            .ThenBy(r => r.Ordinal)
            .ToList();
    }
}
