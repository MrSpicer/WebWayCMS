using NUnit.Framework;

namespace WebWayCMS.ContentZones.Tests;

[TestFixture]
public class WidgetContextTests
{
    private static WidgetContextFrame Frame(WidgetContextFrameKind kind, Guid? id = null)
        => new() { Kind = kind, NodeId = id ?? Guid.NewGuid() };

    [Test]
    public void Empty_HasNoFrames()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WidgetContext.Empty.Frames, Is.Empty);
            Assert.That(WidgetContext.Empty.Items, Is.Empty);
            Assert.That(WidgetContext.ViewDataKey, Is.EqualTo("ContentZone:WidgetContext"));
        });
    }

    [Test]
    public void Push_ReturnsNewContext_LeavesOriginalUnchanged()
    {
        var page = Frame(WidgetContextFrameKind.Page);
        var root = WidgetContext.Empty.Push(page);
        var deeper = root.Push(Frame(WidgetContextFrameKind.Zone));

        Assert.Multiple(() =>
        {
            Assert.That(WidgetContext.Empty.Frames, Is.Empty);
            Assert.That(root.Frames, Has.Count.EqualTo(1));
            Assert.That(deeper.Frames, Has.Count.EqualTo(2));
            Assert.That(deeper.Frames[0], Is.SameAs(page));
        });
    }

    [Test]
    public void Push_Null_Throws()
    {
        Assert.That(() => WidgetContext.Empty.Push(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Items_AreItemFramesInnermostFirst()
    {
        var outer = Frame(WidgetContextFrameKind.Item);
        var inner = Frame(WidgetContextFrameKind.Item);
        var context = WidgetContext.Empty
            .Push(Frame(WidgetContextFrameKind.Page))
            .Push(Frame(WidgetContextFrameKind.Zone))
            .Push(outer)
            .Push(Frame(WidgetContextFrameKind.Zone))
            .Push(inner);

        Assert.That(context.Items, Is.EqualTo(new[] { inner, outer }));
    }

    [Test]
    public void IsAncestorItem_OnlyMatchesItemFrames()
    {
        var item = Guid.NewGuid();
        var zone = Guid.NewGuid();
        var context = WidgetContext.Empty
            .Push(Frame(WidgetContextFrameKind.Zone, zone))
            .Push(Frame(WidgetContextFrameKind.Item, item));

        Assert.Multiple(() =>
        {
            Assert.That(context.IsAncestorItem(item), Is.True);
            Assert.That(context.IsAncestorItem(zone), Is.False);
            Assert.That(context.IsAncestorItem(Guid.NewGuid()), Is.False);
        });
    }

    [Test]
    public void Frame_Defaults_AreEmpty()
    {
        var frame = Frame(WidgetContextFrameKind.Item);
        Assert.Multiple(() =>
        {
            Assert.That(frame.Subjects, Is.Empty);
            Assert.That(frame.ZoneItems, Is.Empty);
            Assert.That(frame.Slot, Is.Null);
            Assert.That(frame.ComponentName, Is.Null);
            Assert.That(frame.Configuration, Is.Null);
        });
    }

    [Test]
    public void Subject_DefaultsToRuntime()
    {
        var subject = new WidgetContextSubject(Guid.NewGuid(), "faqs");
        var item = new WidgetContextZoneItem(Guid.NewGuid(), "Faq", 2, null);
        Assert.Multiple(() =>
        {
            Assert.That(subject.SourceField, Is.Null);
            Assert.That(item.Ordinal, Is.EqualTo(2));
        });
    }
}
