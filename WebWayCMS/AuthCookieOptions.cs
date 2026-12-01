namespace WebWayCMS;

/// <summary>
/// Identity application (sign-in) cookie lifetime, bound from the "AuthCookie" configuration section and applied
/// to the cookie by <c>CmsIdentityRegistration.ConfigureAuthorization</c>. The defaults (8 hours, sliding) suit an
/// admin CMS; <see cref="LifetimeHours"/> must be between <see cref="MinLifetimeHours"/> and
/// <see cref="MaxLifetimeHours"/> (checked at startup). The security stamp is still re-validated every 30 minutes,
/// so a lock or sign-out-everywhere takes effect well before a long lifetime runs out.
/// </summary>
public sealed class AuthCookieOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "AuthCookie";

    /// <summary>Smallest allowed <see cref="LifetimeHours"/>.</summary>
    public const int MinLifetimeHours = 1;

    /// <summary>Largest allowed <see cref="LifetimeHours"/> (30 days).</summary>
    public const int MaxLifetimeHours = 720;

    /// <summary>
    /// How long, in hours, a sign-in stays valid: the authentication ticket's lifetime, and the cookie's expiry
    /// date when the user ticks "Remember me" (otherwise the cookie also ends with the browser session).
    /// Defaults to 8.
    /// </summary>
    public int LifetimeHours { get; set; } = 8;

    /// <summary>
    /// When true (the default), a request made past the halfway point of <see cref="LifetimeHours"/> renews the
    /// cookie, so the lifetime acts as an idle timeout. When false, the user signs in again
    /// <see cref="LifetimeHours"/> after signing in, however active they were.
    /// </summary>
    public bool SlidingExpiration { get; set; } = true;

    /// <summary>Whether <see cref="LifetimeHours"/> is within the allowed range.</summary>
    public bool IsValid() => LifetimeHours is >= MinLifetimeHours and <= MaxLifetimeHours;
}
