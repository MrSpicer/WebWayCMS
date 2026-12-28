using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.Core.Tests.Inheritance;

[TestFixture]
public class WidgetContextFramesTests
{
    private sealed class Settings : WidgetConfiguration
    {
        [ContentRelation("articlelists")]
        public Guid? ListId { get; set; }
    }

    private static readonly Guid Node = Guid.NewGuid();
    private static readonly Guid List = Guid.NewGuid();

    private static PageDTO Page() => new()
    {
        ControllerName = "Blog",
        Version = new ContentVersion
        {
            NodeId = Node, Node = new ContentNode { Id = Node },
            Relations = [new ContentRelation { Name = "config.ListId", TargetNodeId = List }, new ContentRelation { Name = "config.Other", TargetNodeId = Guid.NewGuid() }],
        },
    };

    [Test]
    public void OfPage_IsThePage_AndWhatItsSettingsRelateTo()
    {
        var typed = WidgetContextFrames.OfPage(Page(), typeof(Settings));
        var untyped = WidgetContextFrames.OfPage(Page(), null);

        Assert.Multiple(() =>
        {
            Assert.That(typed.Kind, Is.EqualTo(WidgetContextFrameKind.Page));
            Assert.That((typed.NodeId, typed.ComponentName), Is.EqualTo((Node, "Blog")));
            Assert.That(typed.Subjects, Is.EqualTo(new WidgetContextSubject[] { new(Node, "pages", null), new(List, "articlelists", "ListId") }));
            Assert.That(untyped.Subjects, Is.EqualTo(new WidgetContextSubject[] { new(Node, "pages", null) }));
        });
    }

    [Test]
    public void OfZone_ListsItsWidgetsInOrder()
    {
        var zone = new ContentZoneViewModel
        {
            Id = Node,
            ZoneObjects = [new() { ComponentName = "Second", Ordinal = 2 }, new() { ComponentName = "First", Ordinal = 1 }],
        };

        var frame = WidgetContextFrames.OfZone(zone, "Main");
        var empty = WidgetContextFrames.OfZone(new ContentZoneViewModel { ZoneObjects = null! }, "Main");

        Assert.Multiple(() =>
        {
            Assert.That((frame.Kind, frame.NodeId, frame.Slot), Is.EqualTo((WidgetContextFrameKind.Zone, Node, "Main")));
            Assert.That(frame.ZoneItems.Select(i => i.ComponentName), Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(empty.ZoneItems, Is.Empty);
        });
    }

    [Test]
    public void OfItem_PutsWhatTheWidgetFound_BeforeWhatItsSettingsName()
    {
        var settings = new Settings { ListId = List };
        var found = new WidgetContextSubject(Guid.NewGuid(), "articles");

        var frame = WidgetContextFrames.OfItem(Node, "Article", settings, [found]);
        var plain = WidgetContextFrames.OfItem(Node, "Article", settings);

        Assert.Multiple(() =>
        {
            Assert.That((frame.Kind, frame.NodeId, frame.ComponentName), Is.EqualTo((WidgetContextFrameKind.Item, Node, "Article")));
            Assert.That(frame.Configuration, Is.SameAs(settings));
            Assert.That(frame.Subjects, Is.EqualTo(new[] { found, new(List, "articlelists", "ListId") }));
            Assert.That(plain.Subjects, Has.Count.EqualTo(1));
        });
    }
}
