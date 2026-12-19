namespace WebWayCMS.Data.Models;

/// <summary>
/// What a site's host name serves. It separates the admin from the public site by host name only: a client can send any
/// host name, so it is not access control (a rendering-only host is).
/// </summary>
public enum SiteHostnameKind
{
    /// <summary>The public site and the admin paths.</summary>
    Both = 0,

    /// <summary>The public site only: the admin, preview, account, API and MCP paths answer 404.</summary>
    Public = 1,

    /// <summary>A name meant for the admin. It serves everything, the site's pages included.</summary>
    Admin = 2,
}
