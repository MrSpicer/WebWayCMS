using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>Finds the site a request's host name shows (a singleton).</summary>
public interface ISiteResolver
{
    /// <summary>
    /// The site of <paramref name="host"/>: a stored name with the request's port wins over the bare name. A host name
    /// no site has shows the default site, or is refused (<see cref="SiteOptions.UnknownHost"/>).
    /// </summary>
    SiteResolution Resolve(HostString host);

    /// <summary>The resolution for <paramref name="context"/>'s host name, resolved once per request.</summary>
    SiteResolution Resolve(HttpContext context);
}
