namespace WebWayCMS.ContentApi.Models;

/// <summary>What a write answers: the item, and the version number of its current draft (also the <c>ETag</c>).</summary>
public sealed record SavedContent(Guid? Id, int? VersionNumber);
