namespace WebWayCMS.Data.Services;

/// <summary>Who may be served a media file, and how its response may be cached.</summary>
public enum MediaAccessLevel
{
    /// <summary>Anyone: no image item uses it, or an anonymous visitor may view one that does. Cached publicly.</summary>
    Public = 0,

    /// <summary>The current visitor may view an image that uses it, an anonymous one may not: never stored by a shared cache.</summary>
    Private = 1,

    /// <summary>The current visitor may view no image that uses it: not found.</summary>
    Refused = 2,
}
