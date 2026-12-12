using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Pages;

namespace WebWayCMS.Services.WidgetInheritance;

/// <inheritdoc cref="IWidgetAncestry"/>
/// <remarks>
/// Walks zone → its <c>Owner</c> (a container item or a page) → the item's <c>Zone</c> → … through current-draft
/// relations, the structure the zone editor shows. A visited set stops a cycle.
/// </remarks>
public sealed class WidgetAncestry : IWidgetAncestry
{
    private readonly IContentRelations _relations;
    private readonly IContentStore<ContentZoneItemDTO> _items;
    private readonly IContentStore<PageDTO> _pages;
    private readonly IWidgetRegistry _widgets;
    private readonly IPageControllerRegistry _pageControllers;

    public WidgetAncestry(
        IContentRelations relations,
        IContentStore<ContentZoneItemDTO> items,
        IContentStore<PageDTO> pages,
        IWidgetRegistry widgets,
        IPageControllerRegistry pageControllers)
    {
        _relations = relations ?? throw new ArgumentNullException(nameof(relations));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _pages = pages ?? throw new ArgumentNullException(nameof(pages));
        _widgets = widgets ?? throw new ArgumentNullException(nameof(widgets));
        _pageControllers = pageControllers ?? throw new ArgumentNullException(nameof(pageControllers));
    }

    public async Task<IReadOnlyList<WidgetAncestor>> GetAncestorsAsync(Guid? itemNodeId, Guid? zoneNodeId, CancellationToken ct = default)
    {
        var ancestors = new List<WidgetAncestor>();
        var zone = zoneNodeId is { } z && z != Guid.Empty
            ? z
            : itemNodeId is { } i && i != Guid.Empty
                ? await _relations.GetCurrentDraftTargetAsync(i, ZoneRelations.Zone, ct)
                : null;

        var visited = new HashSet<Guid>();
        while (zone is { } zoneId && visited.Add(zoneId))
        {
            var owner = await _relations.GetCurrentDraftTargetAsync(zoneId, ZoneRelations.Owner, ct);
            if (owner is not { } ownerId)
                break;

            var item = await _items.GetCurrentDraftAsync(ownerId, ct);
            if (item != null)
            {
                var itemConfig = await WidgetConfigurationJson.ResolveConfigurationTypeAsync(_widgets, item.ComponentName, ct);
                ancestors.Add(new WidgetAncestor(WidgetContextFrameKind.Item, ownerId, item.ComponentName, itemConfig)
                {
                    Subjects = ConfiguredSubjects(itemConfig, item.Version)
                });
                zone = await _relations.GetCurrentDraftTargetAsync(ownerId, ZoneRelations.Zone, ct);
                continue;
            }

            var page = await _pages.GetCurrentDraftAsync(ownerId, ct);
            if (page != null)
            {
                var pageConfig = (await _pageControllers.GetByNameAsync(page.ControllerName, ct))?.ConfigurationType;
                ancestors.Add(new WidgetAncestor(WidgetContextFrameKind.Page, ownerId, page.ControllerName, pageConfig)
                {
                    Subjects = [new WidgetContextSubject(ownerId, WidgetInheritOptionsProvider.PageContentType), .. ConfiguredSubjects(pageConfig, page.Version)]
                });
            }
            break;
        }

        return ancestors;
    }

    /// <summary>The targets of a configuration's relations (the version's <c>config.*</c> rows), typed by their declarations.</summary>
    private static List<WidgetContextSubject> ConfiguredSubjects(Type? configType, ContentVersion version)
    {
        if (configType == null)
            return [];

        var relations = version.EffectiveRelations().ToList();
        return RelationProperties.Describe(configType)
            .SelectMany(declared => relations
                .Where(r => r.Name == RelationProperties.ConfigPrefix + declared.Name)
                .OrderBy(r => r.Ordinal)
                .Select(r => new WidgetContextSubject(r.TargetNodeId, declared.Attribute.TargetContentType, declared.Name)))
            .ToList();
    }
}
