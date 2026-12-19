using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Linking;
using WebWayCMS.Models.Page;
using WebWayCMS.ViewComponents;
using WebWayCMS.Widgets.Configuration;
using WebWayCMS.Widgets.Models;

namespace WebWayCMS.Widgets.ViewComponents;

[ContentZoneComponent(
    DisplayName = "Page Navigation",
    Description = "Renders navigation links for published CMS pages.",
    Category = "Navigation",
    ConfigurationType = typeof(PageContentZoneConfiguration),
    IconClass = "fa-sitemap",
    Order = 10
)]
public class PageViewComponent : WidgetViewComponent
{
    private readonly IPageReader _model;
    private readonly ICmsLinkBuilder? _links;

    public PageViewComponent(IPageReader model, ICmsLinkBuilder? links = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _links = links;
    }

    public async Task<IViewComponentResult> InvokeAsync(PageContentZoneConfiguration? config = null)
    {
        config ??= new PageContentZoneConfiguration();
        var index = await _model.GetPageIndexAsync();
        var items = MapNodes(index.Pages, config);
        return ModeView(config, new PageNavigationViewModel { Items = items });
    }

    private List<PageNavigationItem> MapNodes(List<PageTreeNode> nodes, PageContentZoneConfiguration config)
    {
        var filteredNodes = nodes
            .Where(n => n.PageNodeId.HasValue)
            .Where(n => config.ShowDraftPages || n.IsPublished)
            .Where(n => config.ShowHiddenPages || !n.IsHidden);

        if (config.AdminPages)
        {
            filteredNodes = filteredNodes.Where(n => AdminPathPrefix.Matches(n.Path));
        }
        else
        {
            filteredNodes = filteredNodes.Where(n => !AdminPathPrefix.Matches(n.Path));
        }

        return filteredNodes
            .Select(n => new PageNavigationItem
            {
                Title = n.Title,
                Path = Link(n.Path),
                IsPublished = n.IsPublished,
                Children = MapNodes(n.Children, config)
            })
            .ToList();
    }

    /// <summary>The page path with the current culture's URL prefix (unchanged when no link builder is present).</summary>
    private string Link(string path) => _links?.Url(path) ?? path;
}