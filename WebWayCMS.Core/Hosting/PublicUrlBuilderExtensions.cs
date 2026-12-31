namespace WebWayCMS.Hosting;

public static class PublicUrlBuilderExtensions
{
    /// <summary>
    /// The absolute URL of an admin, account or MCP path: at the admin's address when the builder knows one
    /// (<see cref="IAdminUrlBuilder"/>), else at the public one.
    /// </summary>
    public static string AbsoluteForAdmin(this IPublicUrlBuilder urls, string appRelativePath)
    {
        ArgumentNullException.ThrowIfNull(urls);
        return urls is IAdminUrlBuilder admin ? admin.AdminAbsolute(appRelativePath) : urls.Absolute(appRelativePath);
    }

    /// <summary><see cref="AbsoluteForAdmin"/> of a path as the URL helpers return it.</summary>
    public static string AbsoluteForAdminFromRequestPath(this IPublicUrlBuilder urls, string pathIncludingPathBase)
    {
        ArgumentNullException.ThrowIfNull(urls);
        return urls is IAdminUrlBuilder admin
            ? admin.AdminAbsoluteFromRequestPath(pathIncludingPathBase)
            : urls.AbsoluteFromRequestPath(pathIncludingPathBase);
    }
}
