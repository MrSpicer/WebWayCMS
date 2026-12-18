namespace WebWayCMS.Admin.Partials;

/// <summary>
/// The zone editor of a page or page layout that has no version in the selected variant yet: a notice with a button
/// to the item's edit form, which starts the translation (or segment version).
/// </summary>
/// <param name="ContentType">The item's content type key (<c>pages</c> or <c>pagelayouts</c>).</param>
/// <param name="NodeId">The item.</param>
/// <param name="Title">The item's title in the default variant.</param>
/// <param name="IsLayout">Whether the item is a page layout.</param>
/// <param name="IsCulture">Whether the missing variant is a language (else a segment of the default language).</param>
/// <param name="Segment">The segment query value the edit form keeps; null for the default segment.</param>
public sealed record NotInVariantModel(
    string ContentType, Guid NodeId, string Title, bool IsLayout, bool IsCulture, string? Segment);
