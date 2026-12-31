namespace WebWayCMS.Hosting;

/// <summary>
/// The site's public address, bound from the "PublicUrl" configuration section. Every absolute link the CMS sends
/// out of band (account emails: invitation, confirm-email, password reset; the MCP resource-metadata URL and the
/// API-token snippet) is built from <see cref="BaseUrl"/>, never from the request's <c>Host</c> header, which a
/// client chooses: a password-reset request with a forged <c>Host</c> would otherwise mail the victim a valid
/// reset token on a link to the attacker's site. A site can have its own (the <c>PublicUrl:BaseUrl</c>
/// setting), and without either its primary host name is used. Outside Development a host with none of them does not start;
/// in Development the request's own origin is used.
/// </summary>
public sealed class PublicUrlOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "PublicUrl";

    /// <summary>The startup validation message.</summary>
    public const string ValidationMessage =
        "'PublicUrl:BaseUrl' must be an absolute http(s) URL with no query or fragment (e.g. https://www.example.com), " +
        "and it is required outside Development unless the default site has its own or a host name.";

    /// <summary>The startup validation message for <see cref="AdminBaseUrl"/>.</summary>
    public const string AdminValidationMessage =
        "'PublicUrl:AdminBaseUrl' must be an absolute http(s) URL with no query or fragment (e.g. https://admin.example.com), " +
        "or be left out.";

    /// <summary>
    /// The public origin plus any base path the site is served under, e.g. <c>https://www.example.com</c> or
    /// <c>https://example.com/cms</c>. A trailing slash is ignored. Unset means "use the request" (Development only).
    /// </summary>
    public string? BaseUrl { get; set; }

    /// <summary>
    /// The address of the admin, for the links that open it: account emails and the MCP endpoint's. Set as
    /// <see cref="BaseUrl"/> is, when the admin is served under another one. Unset means the site's host name for the admin
    /// when its names are set apart, else the public address. A site can have its own (the <c>PublicUrl:AdminBaseUrl</c> setting).
    /// </summary>
    public string? AdminBaseUrl { get; set; }

    /// <summary>
    /// Whether the value is usable: unset (allowed only when <paramref name="isDevelopment"/>), or an absolute
    /// http/https URL without a query string, fragment or user info.
    /// </summary>
    public bool IsValid(bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(BaseUrl))
            return isDevelopment;

        return TryParse(BaseUrl) != null;
    }

    /// <summary>
    /// <see cref="BaseUrl"/> without its trailing slash, or null when it is unset or invalid.
    /// </summary>
    public string? NormalizedBaseUrl() => string.IsNullOrWhiteSpace(BaseUrl) ? null : TryParse(BaseUrl);

    /// <summary><see cref="AdminBaseUrl"/> without its trailing slash, or null when it is unset or invalid.</summary>
    public string? NormalizedAdminBaseUrl() => string.IsNullOrWhiteSpace(AdminBaseUrl) ? null : TryParse(AdminBaseUrl);

    /// <summary>Whether <see cref="AdminBaseUrl"/> is unset or usable.</summary>
    public bool IsAdminValid() => string.IsNullOrWhiteSpace(AdminBaseUrl) || TryParse(AdminBaseUrl) != null;

    private static string? TryParse(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo))
            return null;

        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }
}
