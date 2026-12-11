using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>Host name rules shared by everything that stores or matches a site's host names.</summary>
public static class SiteHostnames
{
    /// <summary>
    /// The stored form of <paramref name="hostname"/>: trimmed and lowercase, with any port kept (a host name is matched
    /// against the request's <c>Host</c>). Null when it is blank, longer than <see cref="SiteHostnameDTO.HostnameMaxLength"/>,
    /// or holds whitespace, a scheme or a path.
    /// </summary>
    public static string? Normalize(string? hostname)
    {
        var value = hostname?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value) || value.Length > SiteHostnameDTO.HostnameMaxLength)
            return null;

        return value.Any(c => char.IsWhiteSpace(c) || c is '/' or '\\' or '@' or '?' or '#') ? null : value;
    }
}
