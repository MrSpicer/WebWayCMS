namespace WebWayCMS.ContentApi.Models;

/// <summary>An item's versions in one variant, newest first.</summary>
/// <param name="CurrentVersionNumber">The current draft's number, which a restore can expect.</param>
public sealed record ContentVersionList(Guid Id, string Title, int? CurrentVersionNumber, IReadOnlyList<ContentVersionEntry> Versions);
