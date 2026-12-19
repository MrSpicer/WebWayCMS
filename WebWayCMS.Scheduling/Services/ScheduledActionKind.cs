namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>What a due schedule does to its item.</summary>
public enum ScheduledActionKind
{
    /// <summary>Publish the current draft (its <c>PublishStartUtc</c> arrived).</summary>
    Publish,

    /// <summary>Take the live version down (its <c>PublishEndUtc</c> arrived).</summary>
    Unpublish
}
