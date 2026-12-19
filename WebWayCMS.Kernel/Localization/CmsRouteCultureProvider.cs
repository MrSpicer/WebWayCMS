using System.Globalization;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Localization;

/// <summary>
/// The one request culture provider the CMS installs: it reads the culture the route transformer found in a URL
/// prefix (or a preview's <c>?culture=</c>) so the view language and the content language always agree. A bare
/// request uses the site's default culture (the default-only site has none, so the framework default stands).
/// Admin surfaces (<see cref="AdminPathPrefix"/>, the Identity pages) use the admin's selected culture as the
/// <strong>UI culture only</strong> — the formatting culture stays invariant, so posted decimals parse the same in
/// every language. With no selection they keep the neutral UI culture (admin) or follow the public culture (Identity
/// account pages). A host may add further providers after the CMS's.
/// </summary>
public sealed class CmsRouteCultureProvider : RequestCultureProvider
{
    private static readonly object SupportedGate = new();

    /// <summary>The account-management area, which is admin tooling.</summary>
    internal const string ManagePath = "/Identity/Account/Manage";

    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var path = httpContext.Request.Path.ToString();
        var cultures = httpContext.RequestServices.GetService(typeof(ISiteContext)) is ISiteContext site
            ? site.Cultures
            : [];

        var isAdminShell = AdminPathPrefix.Matches(path) || IsOnSegment(path, ManagePath);
        var isIdentity = IsOnSegment(path, "/Identity");
        var selection = AdminCultureSelection.ResolveEnabledCulture(
            httpContext.Items[AdminCultureSelection.SelectionItemKey] as string, cultures);

        if (isAdminShell || (isIdentity && selection != null))
        {
            if (selection != null)
            {
                RegisterSupported(CultureInfo.InvariantCulture.Name, selection);
                return Task.FromResult<ProviderCultureResult?>(
                    new ProviderCultureResult(CultureInfo.InvariantCulture.Name, selection));
            }

            return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(CultureInfo.InvariantCulture.Name));
        }

        // Only the site's enabled cultures are supported; the route transformer records an enabled one, but the
        // provider re-checks so it stays the one place that decides (a paid module or host could set the item).
        string? culture;
        if (SiteCultures.Normalize(httpContext.Items[CmsRequestCulture.ItemKey] as string) is { } requested
            && cultures.Any(c => !c.IsDefault && c.Culture == requested))
        {
            culture = requested;
        }
        else
        {
            // No (supported) prefix: the public view language follows the site's default culture, matching the
            // content read. A default-only site has no cultures, so the framework default (neutral) stands.
            culture = cultures.FirstOrDefault(c => c.IsDefault)?.Culture;
        }

        if (culture is null)
            return Task.FromResult<ProviderCultureResult?>(null);

        RegisterSupported(culture, culture);
        return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(culture));
    }

    /// <summary>
    /// Registers the cultures about to be returned with the framework's supported lists. The request-localization
    /// middleware discards a provider result whose culture is not in <see cref="RequestLocalizationOptions.SupportedCultures"/>
    /// / <c>SupportedUICultures</c> — and those default to the server's culture — so, because this provider is the
    /// authority on which cultures a request may use, it extends them lazily. The lists are replaced rather than
    /// mutated, so a concurrent request never observes a half-written list.
    /// </summary>
    private void RegisterSupported(string formattingCulture, string uiCulture)
    {
        if (Options is not { } options)
            return;

        var formatting = formattingCulture.Length == 0
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo(formattingCulture);
        var ui = CultureInfo.GetCultureInfo(uiCulture);
        lock (SupportedGate)
        {
            options.SupportedCultures = WithCulture(options.SupportedCultures, formatting);
            options.SupportedUICultures = WithCulture(options.SupportedUICultures, ui);
        }
    }

    private static IList<CultureInfo> WithCulture(IList<CultureInfo>? supported, CultureInfo culture)
    {
        var list = supported ?? new List<CultureInfo>();
        if (list.Any(c => string.Equals(c.Name, culture.Name, StringComparison.OrdinalIgnoreCase)))
            return list;
        return new List<CultureInfo>(list) { culture };
    }

    private static bool IsOnSegment(string path, string prefix)
        => path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}
