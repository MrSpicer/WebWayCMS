namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// What a user (or the system) asks to do to content. Every content action passes the
/// <see cref="IContentLifecycle"/> gate as one of these: guards are asked before it, handlers told after it.
/// </summary>
public enum ContentLifecycleAction
{
    /// <summary>Create or edit an item (a zone item's add, update and remove too: a remove saves it inactive).</summary>
    Save = 0,

    /// <summary>Put the current draft live (and, for a page or page layout, its pending zone items).</summary>
    Publish = 1,

    /// <summary>Take the item off the live site.</summary>
    Unpublish = 2,

    /// <summary>Bring back an earlier version as the new current draft.</summary>
    Restore = 3,

    /// <summary>Delete the item (with what its relations take along).</summary>
    Delete = 4,

    /// <summary>Delete one historical version.</summary>
    DeleteVersion = 5,

    /// <summary>Move the item under another parent or into another zone.</summary>
    Move = 6,

    /// <summary>Change the order of a parent's children or a zone's items.</summary>
    Reorder = 7,

    /// <summary>Return a page or page layout and its zone items to a page-history entry.</summary>
    Revert = 8,

    /// <summary>Return a page or page layout and its zone items to what is live.</summary>
    Discard = 9,

    /// <summary>Start a non-default variant from the default (a translation, a segment copy).</summary>
    CreateVariant = 10,

    /// <summary>Delete a non-default variant and its versions.</summary>
    DeleteVariant = 11,

    /// <summary>Send the current draft for approval (<see cref="Models.ContentVersionState.InReview"/>).</summary>
    Submit = 12,

    /// <summary>Approve the current draft (<see cref="Models.ContentVersionState.Approved"/>), so it may be published.</summary>
    Approve = 13,

    /// <summary>Send a draft in review or approved back to <see cref="Models.ContentVersionState.Draft"/>.</summary>
    Reject = 14,

    /// <summary>Bring an item (or a translation) back from the recycle bin.</summary>
    RestoreDeleted = 15,

    /// <summary>Delete a recycle bin entry for good.</summary>
    Purge = 16,

    /// <summary>Replace chosen text in every version of an item (personal data redaction).</summary>
    Redact = 17,
}
