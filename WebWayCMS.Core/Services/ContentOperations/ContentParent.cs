namespace WebWayCMS.Services.ContentOperations;

/// <summary>The item another one is placed under by a containment (a list's articles, a page's child pages, a zone's items).</summary>
/// <param name="ContentType">The parent's content type.</param>
/// <param name="NodeId">The parent.</param>
/// <param name="Relation">The containment's name (the child's relation field), needed only when the child type has several to this parent type.</param>
public sealed record ContentParent(string ContentType, Guid NodeId, string? Relation = null);
