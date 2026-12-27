using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Pages;

namespace WebWayCMS.Routing;

/// <inheritdoc cref="ICmsUrlMatcher"/>
public sealed class CmsUrlMatcher : ICmsUrlMatcher
{
    private readonly ICMSRouteService _routes;
    private readonly IPageControllerRegistry _pageTypes;
    private readonly IContentStore<PageDTO> _pages;
    private readonly ISiteContext? _site;

    /// <param name="site">Without it a path names no culture (tests, a bare host).</param>
    public CmsUrlMatcher(
        ICMSRouteService routes, IPageControllerRegistry pageTypes, IContentStore<PageDTO> pages, ISiteContext? site = null)
    {
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _pageTypes = pageTypes ?? throw new ArgumentNullException(nameof(pageTypes));
        _pages = pages ?? throw new ArgumentNullException(nameof(pages));
        _site = site;
    }

    public CmsUrlPath Read(string? path)
    {
        path = string.IsNullOrEmpty(path) ? "/" : path.ToLowerInvariant();
        if (path.Length > 1 && path.EndsWith('/'))
            path = path.TrimEnd('/');

        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || !IsPrefix(segments[0]))
            return new CmsUrlPath(string.Empty, path, false);

        var rest = "/" + string.Join('/', segments.Skip(1));
        return new CmsUrlPath(segments[0], rest, CmsReservedPaths.IsReserved(rest));
    }

    /// <summary>
    /// Cultures are enabled per site; only a non-default public one is a URL prefix (the default's URLs are bare, and an
    /// admin-only culture's prefix is never stripped, so its paths stay a 404).
    /// </summary>
    private bool IsPrefix(string segment)
        => _site != null && _site.Cultures.Any(c => !c.IsDefault && c.IsPublic
            && string.Equals(c.Culture, segment, StringComparison.OrdinalIgnoreCase));

    public async Task<CmsUrlMatch?> MatchAsync(string path, CancellationToken ct = default)
    {
        var found = await _routes.MatchRouteAsync(path);
        if (found == null)
            return null;

        var route = found.Route;
        var defaults = TryDeserialize<Dictionary<string, string>>(route.DefaultsJson) ?? [];
        if (!defaults.TryGetValue("controller", out var controllerName))
            return null;

        var match = new CmsUrlMatch(
            route, controllerName, defaults.GetValueOrDefault("action", "Index"), found.RouteValues.ToDictionary(v => v.Key, v => (object?)v.Value));
        if (string.Equals(route.OwningContentType, "CodeBased", StringComparison.OrdinalIgnoreCase))
            return match;

        // A route that names its page renders only while that page is visible: a page hidden by containment (e.g. under an
        // unpublished parent) is a 404, never the bare controller.
        PageDTO? page = null;
        if (PageOf(route) is { } pageNodeId)
        {
            page = await _pages.GetAsync(pageNodeId);
            if (page == null)
                return match with { MissingPageNodeId = pageNodeId };
        }

        var pageType = await _pageTypes.GetByNameAsync(page?.ControllerName ?? controllerName, ct);
        if (pageType == null)
            return null;
        return match with
        {
            Page = page,
            PageType = pageType,
            Configuration = page != null
                ? ConfigurationOf(pageType, page)
                : pageType.ConfigurationType is { } type ? DeserializeConfig(null, type, null) : null,
        };
    }

    /// <summary>The page a route names: its owner, or for a widget's route the page the widget is on.</summary>
    private static Guid? PageOf(CMSRouteDTO route)
    {
        if (route.OwningContentType == "Page" && route.OwningContentNodeId.HasValue)
            return route.OwningContentNodeId;
        return TryDeserialize<Dictionary<string, string>>(route.DataTokensJson) is { } tokens
            && tokens.TryGetValue("ParentPageNodeId", out var value)
            && Guid.TryParse(value, out var pageNodeId)
                ? pageNodeId
                : null;
    }

    private static T? TryDeserialize<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
            return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json,
                CmsJson.CaseInsensitive);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The settings of <paramref name="page"/> as its page type's configuration; null when the type has none.</summary>
    internal static object? ConfigurationOf(PageControllerInfo pageType, PageDTO page)
        => pageType.ConfigurationType is { } type
            ? DeserializeConfig(page.ConfigurationJson, type, page.Version.EffectiveRelations())
            : null;

    private static object DeserializeConfig(string? json, Type configurationType, IEnumerable<ContentRelation>? relations)
    {
        object config;
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
            config = Activator.CreateInstance(configurationType)!;
        else
        {
            try
            {
                config = JsonSerializer.Deserialize(json, configurationType,
                    CmsJson.CaseInsensitive)
                    ?? Activator.CreateInstance(configurationType)!;
            }
            catch
            {
                config = Activator.CreateInstance(configurationType)!;
            }
        }

        if (relations != null)
        {
            RelationProperties.Write(
                config,
                relations.Select(r => new RelationValue(r.Name, r.TargetNodeId, r.Ordinal, r.Qualifier)),
                RelationProperties.ConfigPrefix);
        }
        return config;
    }
}
