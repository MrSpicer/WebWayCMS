using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.Core.Tests.Inheritance;

[TestFixture]
public class WidgetInheritanceResolverTests
{
    private IContentRelations _relations = null!;
    private WidgetInheritanceResolver _resolver = null!;

    [SetUp]
    public void SetUp()
    {
        _relations = Substitute.For<IContentRelations>();
        _relations.GetTargetsAtReadContextAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Guid>)[]);
        _relations.GetNodesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, RelationNode>());
        _resolver = new WidgetInheritanceResolver(_relations);
    }

    private static WidgetContextFrame ItemFrame(params WidgetContextSubject[] subjects)
        => new() { Kind = WidgetContextFrameKind.Item, NodeId = Guid.NewGuid(), Subjects = subjects };

    private static WidgetContext Context(params WidgetContextFrame[] frames)
        => frames.Aggregate(WidgetContext.Empty, (c, f) => c.Push(f));

    private static InheritTopicWidgetConfig Bound(string property, InheritBinding binding)
        => new() { InheritBindings = new Dictionary<string, InheritBinding>(StringComparer.OrdinalIgnoreCase) { [property] = binding } };

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new WidgetInheritanceResolver(null!), Throws.ArgumentNullException);

    [Test]
    public void ResolveAsync_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => _resolver.ResolveAsync(null!, new InheritTopicWidgetConfig()), Throws.ArgumentNullException);
            Assert.That(() => _resolver.ResolveAsync(WidgetContext.Empty, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ResolveAsync_NoBindings_LeavesConfigAlone()
    {
        var topic = Guid.NewGuid();
        var config = new InheritTopicWidgetConfig { TopicId = topic };

        await _resolver.ResolveAsync(Context(ItemFrame(new WidgetContextSubject(Guid.NewGuid(), "faqtopics"))), config);

        Assert.That(config.TopicId, Is.EqualTo(topic));
    }

    [Test]
    public async Task ResolveAsync_SelfBinding_NearestFrameWins()
    {
        var outer = Guid.NewGuid();
        var inner = Guid.NewGuid();
        var config = Bound("TopicId", new InheritBinding("faqtopics", null));

        await _resolver.ResolveAsync(Context(
            ItemFrame(new WidgetContextSubject(outer, "faqtopics", "TopicId")),
            new WidgetContextFrame { Kind = WidgetContextFrameKind.Zone, NodeId = Guid.NewGuid() },
            ItemFrame(new WidgetContextSubject(inner, "faqtopics", "TopicId"))), config);

        Assert.That(config.TopicId, Is.EqualTo(inner));
    }

    [Test]
    public async Task ResolveAsync_RuntimeSubject_BeatsConfigured()
    {
        var configured = Guid.NewGuid();
        var runtime = Guid.NewGuid();
        var config = Bound("TopicId", new InheritBinding("faqtopics", null));

        await _resolver.ResolveAsync(Context(ItemFrame(
            new WidgetContextSubject(configured, "faqtopics", "TopicId"),
            new WidgetContextSubject(runtime, "faqtopics"))), config);

        Assert.That(config.TopicId, Is.EqualTo(runtime));
    }

    [Test]
    public async Task ResolveAsync_SeveralConfigured_TakesFirst()
    {
        var first = Guid.NewGuid();
        var config = Bound("TopicId", new InheritBinding("faqtopics", null));

        await _resolver.ResolveAsync(Context(ItemFrame(
            new WidgetContextSubject(first, "faqtopics", "A"),
            new WidgetContextSubject(Guid.NewGuid(), "faqtopics", "B"))), config);

        Assert.That(config.TopicId, Is.EqualTo(first));
    }

    [Test]
    public async Task ResolveAsync_Hop_ReadsTheSubjectsRelation_SingleTakesFirst_ManyTakesAll()
    {
        var faq = Guid.NewGuid();
        Guid[] topics = [Guid.NewGuid(), Guid.NewGuid()];
        _relations.GetTargetsAtReadContextAsync(faq, "FaqTopicId", Arg.Any<CancellationToken>()).Returns(topics);
        var config = new InheritTopicWidgetConfig
        {
            InheritBindings = new Dictionary<string, InheritBinding>
            {
                ["TopicId"] = new("faqs", "FaqTopicId"),
                ["TopicIds"] = new("faqs", "FaqTopicId")
            }
        };

        await _resolver.ResolveAsync(Context(ItemFrame(new WidgetContextSubject(faq, "faqs", "FaqId"))), config);

        Assert.Multiple(() =>
        {
            Assert.That(config.TopicId, Is.EqualTo(topics[0]));
            Assert.That(config.TopicIds, Is.EqualTo(topics));
        });
    }

    [Test]
    public async Task ResolveAsync_NearestHasEmptyRelation_StopsAndClears()
    {
        var outerFaq = Guid.NewGuid();
        _relations.GetTargetsAtReadContextAsync(outerFaq, "FaqTopicId", Arg.Any<CancellationToken>()).Returns([Guid.NewGuid()]);
        var config = Bound("TopicId", new InheritBinding("faqs", "FaqTopicId"));
        config.TopicId = Guid.NewGuid();

        await _resolver.ResolveAsync(Context(
            ItemFrame(new WidgetContextSubject(outerFaq, "faqs")),
            ItemFrame(new WidgetContextSubject(Guid.NewGuid(), "faqs"))), config);

        Assert.That(config.TopicId, Is.Null);
    }

    [Test]
    public async Task ResolveAsync_NoMatchingFrame_ClearsTheField()
    {
        var config = Bound("FaqId", new InheritBinding("faqs", null));
        config.FaqId = Guid.NewGuid();

        await _resolver.ResolveAsync(Context(ItemFrame(new WidgetContextSubject(Guid.NewGuid(), "articles"))), config);

        Assert.That(config.FaqId, Is.EqualTo(Guid.Empty));
    }

    [Test]
    public async Task ResolveAsync_ZoneFramesAreSkipped()
    {
        var config = Bound("TopicId", new InheritBinding("faqtopics", null));

        await _resolver.ResolveAsync(Context(new WidgetContextFrame
        {
            Kind = WidgetContextFrameKind.Zone,
            NodeId = Guid.NewGuid(),
            Subjects = [new WidgetContextSubject(Guid.NewGuid(), "faqtopics")]
        }), config);

        Assert.That(config.TopicId, Is.Null);
    }

    [Test]
    public async Task ResolveAsync_PageFrame_AndSingularPluralMatch()
    {
        var page = Guid.NewGuid();
        var faq = Guid.NewGuid();
        var config = new InheritTopicWidgetConfig
        {
            InheritBindings = new Dictionary<string, InheritBinding>
            {
                ["PageId"] = new("pages", null),
                ["FaqId"] = new("faqs", null)
            }
        };

        await _resolver.ResolveAsync(Context(new WidgetContextFrame
        {
            Kind = WidgetContextFrameKind.Page,
            NodeId = page,
            Subjects = [new WidgetContextSubject(page, "pages"), new WidgetContextSubject(faq, "faq", "FeaturedFaqId")]
        }), config);

        Assert.Multiple(() =>
        {
            Assert.That(config.PageId, Is.EqualTo(page));
            Assert.That(config.FaqId, Is.EqualTo(faq));
        });
    }

    [Test]
    public async Task ResolveAsync_BindingForUnknownProperty_IsIgnored()
    {
        var config = Bound("Heading", new InheritBinding("faqs", null));
        config.Heading = "kept";

        await _resolver.ResolveAsync(Context(ItemFrame(new WidgetContextSubject(Guid.NewGuid(), "faqs"))), config);

        Assert.That(config.Heading, Is.EqualTo("kept"));
    }

    [Test]
    public async Task ResolveAsync_PickedItem_WinsWhenRelated_ElseFirst_ManyIgnoresIt()
    {
        var faq = Guid.NewGuid();
        Guid[] topics = [Guid.NewGuid(), Guid.NewGuid()];
        _relations.GetTargetsAtReadContextAsync(faq, "TopicIds", Arg.Any<CancellationToken>()).Returns(topics);
        var context = Context(ItemFrame(new WidgetContextSubject(faq, "faqs", "FaqId")));
        var picked = new InheritTopicWidgetConfig
        {
            InheritBindings = new Dictionary<string, InheritBinding>
            {
                ["TopicId"] = new("faqs", "TopicIds", topics[1]),
                ["TopicIds"] = new("faqs", "TopicIds", topics[1])
            }
        };
        var stale = Bound("TopicId", new InheritBinding("faqs", "TopicIds", Guid.NewGuid()));

        await _resolver.ResolveAsync(context, picked);
        await _resolver.ResolveAsync(context, stale);

        Assert.Multiple(() =>
        {
            Assert.That(picked.TopicId, Is.EqualTo(topics[1]));
            Assert.That(picked.TopicIds, Is.EqualTo(topics));
            Assert.That(stale.TopicId, Is.EqualTo(topics[0]));
        });
    }

    [Test]
    public async Task ResolveAsync_InferredSubject_IsTypedByItsNode_OncePerRequest()
    {
        var faq = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        _relations.GetNodesAsync(Arg.Is<IEnumerable<Guid>>(ids => ids.Contains(faq)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, RelationNode> { [faq] = new(faq, "faqs", "FAQ") });
        var context = Context(ItemFrame(new WidgetContextSubject(unknown, null), new WidgetContextSubject(faq, null)));

        var first = Bound("FaqId", new InheritBinding("faqs", null));
        var second = Bound("FaqId", new InheritBinding("faqs", null));
        await _resolver.ResolveAsync(context, first);
        await _resolver.ResolveAsync(context, second);

        Assert.Multiple(() =>
        {
            Assert.That(first.FaqId, Is.EqualTo(faq));
            Assert.That(second.FaqId, Is.EqualTo(faq));
        });
        await _relations.Received(1).GetNodesAsync(Arg.Is<IEnumerable<Guid>>(ids => ids.Contains(faq)), Arg.Any<CancellationToken>());
    }

    [TestCase("faqs", "faqs", true)]
    [TestCase("faq", "faqs", true)]
    [TestCase("FAQS", "faq", true)]
    [TestCase("faqs", "faqtopics", false)]
    public void IsSameType_MatchesKeyOrPluralEitherWay(string a, string b, bool expected)
        => Assert.That(WidgetInheritanceResolver.IsSameType(a, b), Is.EqualTo(expected));
}
