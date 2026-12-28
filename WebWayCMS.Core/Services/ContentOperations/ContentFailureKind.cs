namespace WebWayCMS.Services.ContentOperations;

/// <summary>Why a content operation failed, for a caller that answers with a status instead of the message alone.</summary>
public enum ContentFailureKind
{
    /// <summary>An unknown type, item or version, or one the caller may not view.</summary>
    NotFound,

    /// <summary>The lifecycle gate or a field rule refuses the caller.</summary>
    Forbidden,

    /// <summary>An unknown field, a validation or relation error, or a bad culture or segment.</summary>
    Invalid,

    /// <summary>The item changed since the version the caller expected.</summary>
    Stale,

    /// <summary>The item's state does not allow it: still referenced, needs approval, in the recycle bin, the latest version.</summary>
    Refused,

    /// <summary>The content type has no publishing, versions, registry or such a relation.</summary>
    NotSupported,
}
