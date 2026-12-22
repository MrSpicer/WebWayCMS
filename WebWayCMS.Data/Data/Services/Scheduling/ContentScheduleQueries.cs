using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>
/// The scheduling rule, in one place. <see cref="ContentVersion.PublishStartUtc"/> and
/// <see cref="ContentVersion.PublishEndUtc"/> are copied onto every new version and double as display dates, so a
/// date counts as a schedule only when it was still in the future when it took effect:
/// <list type="bullet">
/// <item>a <b>start</b> belongs to the current draft, was later than the version's <c>CreatedUtc</c> (in the future
/// when saved), and the version has never been published (so a schedule publishes a version at most once: an
/// unpublished version is not put back);</item>
/// <item>an <b>end</b> belongs to the live version and is later than its <c>PublishedUtc</c> (in the future when it
/// went live).</item>
/// </list>
/// A back-dated date, a date copied forward onto a later edit, and an end that passed before the publish never fire.
/// </summary>
public static class ContentScheduleQueries
{
    /// <summary>Current drafts whose scheduled start is at or before <paramref name="nowUtc"/>.</summary>
    public static IQueryable<ContentVersion> DueStarts(this IQueryable<ContentVersion> q, DateTime nowUtc)
        => q.ScheduledStarts().Where(v => v.PublishStartUtc <= nowUtc);

    /// <summary>Current drafts whose scheduled start is after <paramref name="nowUtc"/>.</summary>
    public static IQueryable<ContentVersion> PendingStarts(this IQueryable<ContentVersion> q, DateTime nowUtc)
        => q.ScheduledStarts().Where(v => v.PublishStartUtc > nowUtc);

    /// <summary>Live versions whose scheduled end is at or before <paramref name="nowUtc"/>.</summary>
    public static IQueryable<ContentVersion> DueEnds(this IQueryable<ContentVersion> q, DateTime nowUtc)
        => q.ScheduledEnds().Where(v => v.PublishEndUtc <= nowUtc);

    /// <summary>Live versions whose scheduled end is after <paramref name="nowUtc"/>.</summary>
    public static IQueryable<ContentVersion> PendingEnds(this IQueryable<ContentVersion> q, DateTime nowUtc)
        => q.ScheduledEnds().Where(v => v.PublishEndUtc > nowUtc);

    /// <summary>
    /// Whether <paramref name="version"/> is a current draft waiting on its scheduled start (the in-memory form of
    /// <see cref="PendingStarts"/>): publishing it now would jump the schedule, so a publish schedules it instead.
    /// </summary>
    public static bool IsPendingStart(ContentVersion version, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(version);
        return version.IsCurrentDraft
            && ContentVersionStates.IsPending(version.State)
            && version.PublishedUtc == null
            && version.PublishStartUtc is { } start
            && start > version.CreatedUtc
            && start > nowUtc;
    }

    /// <summary>What a publish of a version waiting on its start answers (the admin shows the time in local time).</summary>
    public static string ScheduledPublishMessage(DateTime startUtc)
        => $"Scheduled: goes live at {startUtc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)} UTC.";

    private static IQueryable<ContentVersion> ScheduledStarts(this IQueryable<ContentVersion> q)
        => q.Where(v => v.IsCurrentDraft && !v.Node.IsDeleted).Where(v => (v.State == ContentVersionState.Draft
                                         || v.State == ContentVersionState.InReview
                                         || v.State == ContentVersionState.Approved)
                                     && v.PublishedUtc == null
                                     && v.PublishStartUtc != null
                                     && v.PublishStartUtc > v.CreatedUtc);

    private static IQueryable<ContentVersion> ScheduledEnds(this IQueryable<ContentVersion> q)
        => q.Where(v => v.State == ContentVersionState.Published
                                      && !v.Node.IsDeleted
                                      && v.PublishEndUtc != null
                                      && (v.PublishedUtc == null || v.PublishEndUtc > v.PublishedUtc));
}
