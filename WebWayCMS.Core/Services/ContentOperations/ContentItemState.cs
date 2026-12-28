using WebWayCMS.Models.Shared;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>An item's draft and published state in the asked variant, and every variant it has.</summary>
public sealed record ContentItemState(
    bool IsPublished, bool HasDraft, int? CurrentVersionNumber, IReadOnlyList<ContentVariantSummary> Variants);
