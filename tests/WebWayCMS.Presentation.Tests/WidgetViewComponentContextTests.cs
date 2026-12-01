using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Article;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class WidgetViewComponentContextTests
{
    private InheritTestWidgetViewComponent _component = null!;

    [SetUp]
    public void SetUp()
    {
        _component = new InheritTestWidgetViewComponent();
        WidgetComponentHarness.Attach(_component);
    }

    private WidgetContext? Stored => _component.ViewData[WidgetContext.ViewDataKey] as WidgetContext;

    [Test]
    public void WidgetContext_DefaultsToEmpty_ElseReadsViewData()
    {
        Assert.That(_component.Context, Is.SameAs(WidgetContext.Empty));

        var context = WidgetContext.Empty.Push(new WidgetContextFrame { Kind = WidgetContextFrameKind.Page, NodeId = Guid.NewGuid() });
        _component.ViewData[WidgetContext.ViewDataKey] = context;

        Assert.That(_component.Context, Is.SameAs(context));
    }

    [Test]
    public void ModeView_PushesAnItemFrame_RuntimeSubjectsThenConfiguredInDeclarationOrder()
    {
        var parent = WidgetContext.Empty.Push(new WidgetContextFrame { Kind = WidgetContextFrameKind.Zone, NodeId = Guid.NewGuid() });
        _component.ViewData[WidgetContext.ViewDataKey] = parent;
        var item = Guid.NewGuid();
        var faq = Guid.NewGuid();
        var topic = Guid.NewGuid();
        var runtime = Guid.NewGuid();
        var config = new InheritWidgetConfig { ZoneItemNodeId = item, FaqId = faq, TopicIds = [topic] };

        _component.Provide(runtime, "faqs");
        _component.Provide(Guid.Empty, "faqs");
        _component.Render(config);

        var frame = Stored!.Frames[^1];
        Assert.Multiple(() =>
        {
            Assert.That(Stored.Frames, Has.Count.EqualTo(2));
            Assert.That(frame.Kind, Is.EqualTo(WidgetContextFrameKind.Item));
            Assert.That(frame.NodeId, Is.EqualTo(item));
            Assert.That(frame.ComponentName, Is.EqualTo("InheritTestWidget"));
            Assert.That(frame.Configuration, Is.SameAs(config));
            Assert.That(frame.Subjects, Is.EqualTo(new[]
            {
                new WidgetContextSubject(runtime, "faqs"),
                new WidgetContextSubject(faq, "faqs", "FaqId"),
                new WidgetContextSubject(topic, "faqtopics", "TopicIds")
            }));
            Assert.That(parent.Frames, Has.Count.EqualTo(1), "the parent's context is unchanged");
        });
    }

    [Test]
    public void ModeView_NotAZoneItem_PushesNothing()
    {
        _component.Render(new InheritWidgetConfig());
        _component.Render(null);

        Assert.That(Stored, Is.Null);
    }

    [Test]
    public void ModeView_Single_InfersTheRenderedItem_FromTheModelOrItsProperty()
    {
        var direct = Guid.NewGuid();
        var held = Guid.NewGuid();
        var config = new InheritWidgetConfig { ZoneItemNodeId = Guid.NewGuid() };

        _component.Render(config, new ArticleViewModel { NodeId = direct });
        var fromModel = Stored!.Frames[^1].Subjects;
        _component.Render(config, new InferWrapperModel { Article = new ArticleViewModel { NodeId = held } });
        var fromProperty = Stored!.Frames[^1].Subjects;

        Assert.Multiple(() =>
        {
            Assert.That(fromModel, Is.EqualTo(new[] { new WidgetContextSubject(direct, null) }));
            Assert.That(fromProperty, Is.EqualTo(new[] { new WidgetContextSubject(held, null) }));
        });
    }

    [Test]
    public void ModeView_NothingToInfer_ListMode_OrAnExplicitSubject_InfersNothing()
    {
        var single = new InheritWidgetConfig { ZoneItemNodeId = Guid.NewGuid() };
        var list = new InheritWidgetConfig
        {
            ZoneItemNodeId = Guid.NewGuid(),
            Metadata = new WidgetMetadata { DisplayMode = WidgetDisplayMode.List }
        };

        _component.Render(single, new ArticleViewModel { NodeId = Guid.Empty });
        var emptyId = Stored!.Frames[^1].Subjects;
        _component.Render(single, new InferWrapperModel());
        var noItem = Stored!.Frames[^1].Subjects;
        _component.Render(list, new ArticleViewModel { NodeId = Guid.NewGuid() });
        var listMode = Stored!.Frames[^1].Subjects;
        var explicitId = Guid.NewGuid();
        _component.Provide(explicitId, "faqs");
        _component.Render(single, new ArticleViewModel { NodeId = Guid.NewGuid() });
        var provided = Stored!.Frames[^1].Subjects;

        Assert.Multiple(() =>
        {
            Assert.That(emptyId, Is.Empty);
            Assert.That(noItem, Is.Empty);
            Assert.That(listMode, Is.Empty);
            Assert.That(provided, Is.EqualTo(new[] { new WidgetContextSubject(explicitId, "faqs") }));
        });
    }

    [TestCase(null)]
    [TestCase(" ")]
    public void ProvideSubject_NoType_Throws(string? type)
        => Assert.That(() => _component.Provide(Guid.NewGuid(), type!), Throws.InstanceOf<ArgumentException>());

    [Test]
    public void IsWidgetRouteRequest_RouteOwnedByAnAncestor_DoesNotCount()
    {
        var ancestor = Guid.NewGuid();
        _component.HttpContext.Items["CMS:RouteData"] = new CMSRouteDTO
        {
            OwningContentNodeId = ancestor,
            DataTokensJson = "{\"ParentPageNodeId\":\"x\"}"
        };

        var before = _component.OnWidgetRoute();
        _component.ViewData[WidgetContext.ViewDataKey] = WidgetContext.Empty
            .Push(new WidgetContextFrame { Kind = WidgetContextFrameKind.Item, NodeId = ancestor });

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.True);
            Assert.That(_component.OnWidgetRoute(), Is.False);
        });
    }
}
