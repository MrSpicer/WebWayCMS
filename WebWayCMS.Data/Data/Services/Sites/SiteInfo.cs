namespace WebWayCMS.Data.Services.Sites;

/// <summary>A site as listed by <see cref="ISiteService.ListAsync"/>.</summary>
/// <param name="Hostnames">Lowercase host names, the primary one first.</param>
public sealed record SiteInfo(Guid Id, string Name, bool IsDefault, IReadOnlyList<string> Hostnames);
