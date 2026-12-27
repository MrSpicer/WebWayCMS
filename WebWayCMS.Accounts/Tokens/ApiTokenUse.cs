using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Accounts.Tokens;

/// <summary>
/// Something a personal access token works for. A module that accepts tokens registers one as a singleton: the API tokens page
/// then shows for whoever holds <paramref name="Permission"/>, and a limited token always carries that permission.
/// </summary>
/// <param name="Permission">The named permission a caller needs to use it (<c>mcp.use</c>).</param>
/// <param name="DisplayName">Its English name; the translation comes from any package's resource.</param>
public sealed record ApiTokenUse(string Permission, string DisplayName)
{
    /// <summary>How to set a program up with a new token, shown once with it; null shows nothing.</summary>
    public Func<HttpContext, string, ApiTokenSetup>? Setup { get; init; }
}
