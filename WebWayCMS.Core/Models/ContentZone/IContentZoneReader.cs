namespace WebWayCMS.Models.ContentZone;

/// <summary>
/// The zones a page renders and what they hold, at the read context (view components and the zone editor). The
/// <c>GetOrCreate…</c> reads create a missing zone as the system: a zone exists from the first time it is rendered.
/// </summary>
public interface IContentZoneReader
{
    Task<ContentZoneViewModel> GetOrCreateViewModelByPageSlotAsync(Guid pageNodeId, string slotName, CancellationToken ct = default);
    Task<ContentZoneViewModel?> GetViewModelByPageSlotAsync(Guid pageNodeId, string slotName, CancellationToken ct = default);
    Task<ContentZoneViewModel> GetOrCreateViewModelByItemSlotAsync(Guid parentItemNodeId, string slotName, CancellationToken ct = default);
    Task<ContentZoneViewModel?> GetViewModelByItemSlotAsync(Guid parentItemNodeId, string slotName, CancellationToken ct = default);
    Task<ContentZoneViewModel?> GetViewModelByIdAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>The zone slots assigned directly to a page or page layout (the root), ordered by slot name.</summary>
    Task<IReadOnlyList<PageZoneSlot>> GetPageZoneSlotsAsync(Guid pageNodeId, CancellationToken ct = default);

    /// <summary>
    /// The zone slots the widgets own, by widget and ordered by slot name; a widget with none is left out. A slot stays when the
    /// widget's view no longer shows it.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PageZoneSlot>>> GetItemZoneSlotsAsync(
        IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default);

    /// <summary>The root (page or page layout) whose zone tree contains the zone, or null for an ownerless zone.</summary>
    Task<Guid?> GetParentPageNodeForZoneAsync(Guid zoneNodeId, CancellationToken ct = default);

    /// <summary>The root (page or page layout) whose zone tree contains the item, or null when the item is missing or ownerless.</summary>
    Task<Guid?> GetParentPageNodeForItemAsync(Guid itemNodeId, CancellationToken ct = default);

    /// <summary>
    /// The zones owned by the page's active widgets that hold active widgets, labelled "{widget} › {slot}" —
    /// what the page zone editor's Unplaced panel offers when it did not render one (<see cref="ZoneEditRenderLog"/>).
    /// </summary>
    Task<IReadOnlyList<UnplacedZoneCandidate>> GetUnplacedCandidatesAsync(Guid pageNodeId, CancellationToken ct = default);
}
