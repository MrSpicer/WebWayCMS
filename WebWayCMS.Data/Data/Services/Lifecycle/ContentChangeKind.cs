namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>What one committed store write did to one item.</summary>
public enum ContentChangeKind
{
    /// <summary>A new item and its first draft.</summary>
    Created = 0,

    /// <summary>A new current draft of an existing item.</summary>
    Edited = 1,

    /// <summary>The current draft went live.</summary>
    Published = 2,

    /// <summary>The item went off the live site.</summary>
    Unpublished = 3,

    /// <summary>A publish was undone because a follow-up step (e.g. route registration) failed.</summary>
    PublishReverted = 4,

    /// <summary>An earlier version became the new current draft.</summary>
    Restored = 5,

    /// <summary>The item was deleted.</summary>
    Deleted = 6,

    /// <summary>One historical version was deleted.</summary>
    VersionDeleted = 7,

    /// <summary>The current draft was sent for approval.</summary>
    Submitted = 8,

    /// <summary>The current draft was approved.</summary>
    Approved = 9,

    /// <summary>The current draft was sent back to Draft.</summary>
    Rejected = 10,

    /// <summary>The item (or one variant of it) came back from the recycle bin as an unpublished draft.</summary>
    RestoredFromBin = 11,

    /// <summary>The item (or one variant of it) was deleted for good from the recycle bin.</summary>
    Purged = 12,

    /// <summary>Chosen text was replaced in the item's versions (personal data redaction).</summary>
    Redacted = 13,
}
