namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// The site that work outside a request runs in (boot steps, background services, registry loads, the fresh scope opened
/// after a write). It follows the async flow, as <see cref="Lifecycle.IContentActorContext.UseSystem"/> does, so every DI
/// scope created inside it reads and writes that site. An open scope wins over the request's host name, and scopes
/// nest: the inner one counts until it is disposed. Without a scope and without a request there is no site, and a read of
/// site content throws.
/// </summary>
public interface ISiteScope
{
    /// <summary>Whether a scope is open on this async flow (<see cref="UseNoSite"/> included).</summary>
    bool IsOpen { get; }

    /// <summary>The open scope's site; null when none is open or the open one has no site.</summary>
    Guid? SiteId { get; }

    /// <summary>Runs what follows in <paramref name="siteId"/> until the handle is disposed.</summary>
    IDisposable Use(Guid siteId);

    /// <summary>
    /// Declares that what follows belongs to no site (roles, tokens, log maintenance) until the handle is disposed:
    /// reads of site content then find nothing, and creating site content throws.
    /// </summary>
    IDisposable UseNoSite();
}
