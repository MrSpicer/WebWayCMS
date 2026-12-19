namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>One schedule that is due now.</summary>
/// <param name="Kind">Publish or unpublish.</param>
/// <param name="NodeId">The item.</param>
/// <param name="ContentTypeKey">The item's content type (its admin handler's key).</param>
/// <param name="VersionId">The version carrying the schedule: the current draft for a publish, the live version for an unpublish.</param>
/// <param name="DueUtc">When it fell due.</param>
public sealed record ScheduledAction(
    ScheduledActionKind Kind, Guid NodeId, string ContentTypeKey, Guid VersionId, DateTime DueUtc,
    string Culture = "", string Segment = "");
