using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.ContentTypes;

/// <summary>One recently changed item: its current draft's title, change note, state and save time.</summary>
public sealed record RecentContentItem(
    Guid NodeId,
    string ContentTypeKey,
    string Title,
    string? ChangeNote,
    ContentVersionState State,
    DateTime ChangedUtc,
    bool IsLive);
