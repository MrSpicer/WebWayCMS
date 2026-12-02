namespace WebWayCMS.Hosting;

/// <summary>
/// Builds absolute URLs for links that leave the request (emails, metadata headers, copy-paste snippets) from the
/// configured <see cref="PublicUrlOptions.BaseUrl"/>, so a client-chosen <c>Host</c> header never reaches them.
/// </summary>
public interface IPublicUrlBuilder
{
    /// <summary>
    /// The absolute URL of <paramref name="appRelativePath"/>, a path relative to the application root (it does not
    /// include the request's <c>PathBase</c>), optionally followed by a query string.
    /// </summary>
    string Absolute(string appRelativePath);

    /// <summary>
    /// The absolute URL of a path as the URL helpers return it (<c>Url.Page</c>, <c>Url.Action</c>: it starts with
    /// the request's <c>PathBase</c>, which is removed before the configured base URL is applied).
    /// </summary>
    string AbsoluteFromRequestPath(string pathIncludingPathBase);
}
