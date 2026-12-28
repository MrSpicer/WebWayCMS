using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;

namespace WebWayCMS.Services.WidgetInheritance;

/// <summary>
/// The frames a page, a zone and a widget add to the <see cref="WidgetContext"/> the widgets below them inherit from, the same
/// for a page that is rendered and one that is read as data.
/// </summary>
public static class WidgetContextFrames
{
    /// <summary>
    /// The root frame: the page itself (type <c>pages</c>) and the targets of its configuration's relations
    /// (<c>config.*</c> rows on the page's version, typed by <paramref name="configurationType"/>).
    /// </summary>
    public static WidgetContextFrame OfPage(PageDTO page, Type? configurationType)
    {
        ArgumentNullException.ThrowIfNull(page);
        var subjects = new List<WidgetContextSubject> { new(page.Version.Node.Id, WidgetInheritOptionsProvider.PageContentType, null) };
        if (configurationType != null)
        {
            var relations = page.Version.EffectiveRelations().ToList();
            foreach (var declared in RelationProperties.Describe(configurationType))
            {
                subjects.AddRange(relations
                    .Where(r => r.Name == RelationProperties.ConfigPrefix + declared.Name)
                    .OrderBy(r => r.Ordinal)
                    .Select(r => new WidgetContextSubject(r.TargetNodeId, declared.Attribute.TargetContentType, declared.Name)));
            }
        }

        return new WidgetContextFrame
        {
            Kind = WidgetContextFrameKind.Page,
            NodeId = page.Version.Node.Id,
            ComponentName = page.ControllerName,
            Subjects = subjects
        };
    }

    /// <summary>A zone's frame: its items, each widget's siblings.</summary>
    public static WidgetContextFrame OfZone(ContentZoneViewModel zone, string slot)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return new WidgetContextFrame
        {
            Kind = WidgetContextFrameKind.Zone,
            NodeId = zone.Id,
            Slot = slot,
            ZoneItems = (zone.ZoneObjects ?? [])
                .OrderBy(i => i.Ordinal)
                .Select(i => new WidgetContextZoneItem(i.Id, i.ComponentName, i.Ordinal, i.ComponentProperties))
                .ToList()
        };
    }

    /// <summary>
    /// A widget's frame: the content it found at runtime (<paramref name="found"/>), then every content relation
    /// its settings hold.
    /// </summary>
    public static WidgetContextFrame OfItem(
        Guid itemNodeId, string componentName, WidgetConfiguration configuration, IEnumerable<WidgetContextSubject>? found = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new WidgetContextFrame
        {
            Kind = WidgetContextFrameKind.Item,
            NodeId = itemNodeId,
            ComponentName = componentName,
            Configuration = configuration,
            Subjects = [.. found ?? [], .. ConfiguredSubjects(configuration)]
        };
    }

    /// <summary>Every non-empty <c>[ContentRelation]</c> value of <paramref name="config"/>, in declaration order.</summary>
    private static IEnumerable<WidgetContextSubject> ConfiguredSubjects(WidgetConfiguration config)
    {
        var declared = RelationProperties.Describe(config.GetType());
        return RelationProperties.Read(config).Select(value => new WidgetContextSubject(
            value.TargetNodeId,
            declared.First(d => d.Name == value.Name).Attribute.TargetContentType,
            value.Name));
    }
}
