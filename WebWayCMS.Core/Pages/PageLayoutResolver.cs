using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Pages;

/// <inheritdoc cref="IPageLayoutResolver"/>
public sealed class PageLayoutResolver : IPageLayoutResolver
{
    private readonly IContentStore<PageLayoutDTO> _layouts;
    private readonly ISiteContext _siteContext;
    private readonly ISiteService _sites;

    // Per request (scoped): every layout zone of a render asks, so the store is read once.
    private List<PageLayoutDTO>? _all;
    private (bool Loaded, Guid? Value) _siteDefault;

    public PageLayoutResolver(IContentStore<PageLayoutDTO> layouts, ISiteContext siteContext, ISiteService sites)
    {
        _layouts = layouts ?? throw new ArgumentNullException(nameof(layouts));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
    }

    public async Task<ResolvedPageLayout?> ResolveForPageAsync(PageDTO? page, object? configuration, CancellationToken ct = default)
    {
        if (configuration is PageConfiguration { PageLayoutNodeId: { } chosen } && chosen != Guid.Empty
            && await FindAsync(chosen, ct) is { } own)
            return own;

        return await SiteDefaultAsync(ct);
    }

    public async Task<ResolvedPageLayout?> ResolveForFileAsync(HttpContext httpContext, string viewName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (string.IsNullOrWhiteSpace(viewName))
            return null;

        if (httpContext.Items[ResolvedPageLayout.ItemKey] is ResolvedPageLayout own && Names(own.ViewName, viewName))
            return own;

        if (await SiteDefaultAsync(ct) is { } siteDefault && Names(siteDefault.ViewName, viewName))
            return siteDefault;

        return (await AllAsync(ct))
            .Where(l => Names(l.ViewName, viewName))
            .OrderBy(l => l.Version.Node.CreatedUtc)
            .ThenBy(l => l.Version.NodeId)
            .Select(ToResolved)
            .FirstOrDefault();
    }

    private async Task<ResolvedPageLayout?> SiteDefaultAsync(CancellationToken ct)
    {
        if (!_siteDefault.Loaded)
        {
            var siteId = _siteContext.SiteId;
            var site = siteId.HasValue ? await _sites.GetAsync(siteId.Value, ct) : null;
            _siteDefault = (true, site?.DefaultPageLayoutNodeId);
        }

        return _siteDefault.Value is { } nodeId ? await FindAsync(nodeId, ct) : null;
    }

    private async Task<ResolvedPageLayout?> FindAsync(Guid nodeId, CancellationToken ct)
        => (await AllAsync(ct)).Where(l => l.Version.NodeId == nodeId).Select(ToResolved).FirstOrDefault();

    // Every layout readable at the request's read context (published; drafts in a preview). A site has few.
    private async Task<List<PageLayoutDTO>> AllAsync(CancellationToken ct)
        => _all ??= (await _layouts.GetAllAsync(ct))
            .Where(l => !string.IsNullOrWhiteSpace(l.ViewName))
            .ToList();

    private static ResolvedPageLayout ToResolved(PageLayoutDTO layout) => new(layout.Version.NodeId, layout.ViewName);

    private static bool Names(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
