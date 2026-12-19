using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>A host name as <see cref="ISiteRegistry"/> holds it: the site it shows and what it serves.</summary>
public sealed record SiteHostnameInfo(Guid SiteId, SiteHostnameKind Kind);
