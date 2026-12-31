namespace WebWayCMS.Hosting;

/// <summary>
/// Builds absolute URLs of the admin, account and MCP paths, which a site can serve under an address of their own
/// (<see cref="PublicUrlOptions.AdminBaseUrl"/>, a host name set apart). Use it through
/// <see cref="PublicUrlBuilderExtensions"/>: a host's own <see cref="IPublicUrlBuilder"/> need not have it.
/// </summary>
public interface IAdminUrlBuilder
{
    /// <summary>As <see cref="IPublicUrlBuilder.Absolute"/>, at the admin's address.</summary>
    string AdminAbsolute(string appRelativePath);

    /// <summary>As <see cref="IPublicUrlBuilder.AbsoluteFromRequestPath"/>, at the admin's address.</summary>
    string AdminAbsoluteFromRequestPath(string pathIncludingPathBase);
}
