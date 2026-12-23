namespace WebWayCMS.PersonalData;

/// <summary>One scheduled publish or unpublish set by a user, listed before the user's data is erased.</summary>
/// <param name="NodeId">The item whose schedule is cancelled.</param>
/// <param name="ContentTypeKey">The item's content type.</param>
/// <param name="Title">The version's title.</param>
/// <param name="Culture">The variant culture (empty for the default).</param>
/// <param name="Segment">The variant segment (empty for the default).</param>
/// <param name="Kind">"Publish" or "Unpublish".</param>
/// <param name="DueUtc">When the schedule is due.</param>
/// <param name="SiteId">The site of the item; null for a tenant-scoped item.</param>
/// <param name="TenantId">The tenant whose database holds the item.</param>
public sealed record PersonalDataScheduledPublish(
    Guid NodeId,
    string ContentTypeKey,
    string Title,
    string Culture,
    string Segment,
    string Kind,
    DateTime DueUtc,
    Guid? SiteId,
    Guid TenantId);
