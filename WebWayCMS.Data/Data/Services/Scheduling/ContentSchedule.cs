namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>An item's pending schedule (for status badges): a draft due to go live, and/or a live version due to come down.</summary>
/// <param name="PublishUtc">When the current draft will be published; null when none is scheduled.</param>
/// <param name="UnpublishUtc">When the live version will be taken down; null when none is scheduled.</param>
public sealed record ContentSchedule(DateTime? PublishUtc, DateTime? UnpublishUtc);
