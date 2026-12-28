using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Models.Shared;

public sealed class VersionHistoryViewModel
{
    public string ContentType { get; init; } = string.Empty;
    public Guid NodeId { get; init; }
    public string ItemTitle { get; set; } = string.Empty;
    public string BackUrl { get; set; } = string.Empty;

    /// <summary>
    /// A local URL the history page was opened from (e.g. the page zone editor). It replaces
    /// <see cref="BackUrl"/> and is carried through the page's restore/delete forms.
    /// </summary>
    public string? ReturnUrl { get; set; }

    /// <summary>The current draft's version number (a restore's expected version), when known.</summary>
    public int? CurrentVersionNumber { get; set; }

    public string? ParentKey { get; init; }
    public string? ChildType { get; init; }

    /// <summary>
    /// True when the rows include other items' versions (a container's page lists the widgets inside it):
    /// the page shows a Widget column, and each row's restore expects its own item's current version.
    /// </summary>
    public bool IsCombined { get; init; }

    public List<VersionItemViewModel> Versions { get; init; } = new();

    /// <summary>
    /// Keeps only <paramref name="variant"/>'s versions and recomputes "latest", the current version number (and the heading) within that variant:
    /// version numbers count up per variant, so the newest default version says nothing about a translation's. A
    /// combined history already computes latest per widget and is only filtered.
    /// </summary>
    public void RestrictToVariant(ContentVariant variant)
    {
        // A handler that already built this variant's rows (the zone container's combined history, or a
        // variant-filtered handler) computed latest and the title against it; leave them alone. A mixed history
        // (the top-level handler reads every variant) must be recomputed after its other rows are dropped.
        var mixed = Versions.Any(v => v.Culture != variant.Culture || v.Segment != variant.Segment);
        Versions.RemoveAll(v => v.Culture != variant.Culture || v.Segment != variant.Segment);
        if (!IsCombined)
            CurrentVersionNumber = Versions.FirstOrDefault(v => v.IsCurrentDraft)?.Version ?? (mixed ? null : CurrentVersionNumber);
        if (!mixed || Versions.Count == 0 || IsCombined)
            return;

        var newest = Versions.MaxBy(v => v.Version)!;
        foreach (var version in Versions)
            version.IsLatest = version.Version == newest.Version;
        ItemTitle = newest.Title;
    }
}
