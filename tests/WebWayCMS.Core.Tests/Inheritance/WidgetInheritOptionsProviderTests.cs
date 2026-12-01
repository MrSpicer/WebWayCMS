using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Forms;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.Core.Tests.Inheritance;

[TestFixture]
public class WidgetInheritOptionsProviderTests
{
    private IWidgetAncestry _ancestry = null!;
    private IWidgetRegistry _widgets = null!;
    private ContentRelationRegistry _relations = null!;
    private HandlerRegistryStub _handlers = null!;
    private IContentRelations _contentRelations = null!;
    private WidgetInheritOptionsProvider _provider = null!;

    private static readonly WidgetAncestor FaqItem = new(WidgetContextFrameKind.Item, Guid.NewGuid(), "Faq", typeof(InheritFaqWidgetConfig));
    private static readonly WidgetAncestor ConfiguredPage = new(WidgetContextFrameKind.Page, Guid.NewGuid(), "Configured", typeof(InheritPageConfig));

    [SetUp]
    public void SetUp()
    {
        _ancestry = Substitute.For<IWidgetAncestry>();
        _widgets = InheritanceTestSupport.Widgets();
        _handlers = InheritanceTestSupport.Handlers();
        _relations = new ContentRelationRegistry(_handlers, _widgets, InheritanceTestSupport.PageControllers());
        _contentRelations = Substitute.For<IContentRelations>();
        _contentRelations.GetCurrentDraftTargetsAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<Guid>)[]);
        _provider = new WidgetInheritOptionsProvider(_ancestry, _widgets, _relations, _handlers, _contentRelations);
    }

    private static IEnumerable<(string Type, string? Relation, string Label)> Flat(IReadOnlyList<WidgetInheritOption> options)
        => options.Select(o => (o.Binding.ContentType, o.Binding.Relation, o.Label));

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new WidgetInheritOptionsProvider(null!, _widgets, _relations, _handlers, _contentRelations), Throws.ArgumentNullException);
            Assert.That(() => new WidgetInheritOptionsProvider(_ancestry, null!, _relations, _handlers, _contentRelations), Throws.ArgumentNullException);
            Assert.That(() => new WidgetInheritOptionsProvider(_ancestry, _widgets, null!, _handlers, _contentRelations), Throws.ArgumentNullException);
            Assert.That(() => new WidgetInheritOptionsProvider(_ancestry, _widgets, _relations, null!, _contentRelations), Throws.ArgumentNullException);
            Assert.That(() => new WidgetInheritOptionsProvider(_ancestry, _widgets, _relations, _handlers, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void GetOptions_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => _provider.GetOptions(null!, []), Throws.ArgumentNullException);
            Assert.That(() => _provider.GetOptions(typeof(InheritTopicWidgetConfig), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void GetOptions_TopLevel_OrNoRelationFields_IsEmpty()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_provider.GetOptions(typeof(InheritTopicWidgetConfig), []), Is.Empty);
            Assert.That(_provider.GetOptions(typeof(InheritTopicUpsertViewModel), [FaqItem]), Is.Empty);
        });
    }

    [Test]
    public void GetOptions_ContainerItem_OffersTheSubjectAndItsHops_ManyRelationsFirst()
    {
        var options = _provider.GetOptions(typeof(InheritTopicWidgetConfig), [FaqItem]);

        Assert.Multiple(() =>
        {
            Assert.That(options.Keys, Is.EquivalentTo(new[] { "TopicId", "TopicIds", "FaqId" }));
            Assert.That(Flat(options["topicid"]), Is.EqualTo(new[]
            {
                ("faqs", (string?)"TopicIds", "FAQ › Topics"),
                ("faqs", "FaqTopicId", "FAQ › FAQ Topic")
            }));
            Assert.That(Flat(options["TopicIds"]), Is.EqualTo(Flat(options["TopicId"])));
            Assert.That(Flat(options["FaqId"]), Is.EqualTo(new[]
            {
                ("faqs", (string?)null, "FAQ"),
                ("faqs", "RelatedFaqId", "FAQ › Related Faq Id")
            }));
        });
    }

    [Test]
    public void GetOptions_Page_OffersItselfAndItsConfiguredTypes_NotConfigRelationsAsHops()
    {
        var options = _provider.GetOptions(typeof(InheritTopicWidgetConfig), [ConfiguredPage]);

        Assert.Multiple(() =>
        {
            Assert.That(Flat(options["PageId"]), Is.EqualTo(new[] { ("pages", (string?)null, "Page") }));
            Assert.That(options["FaqId"].Select(o => o.Binding.Relation), Does.Not.Contain("config.FeaturedFaqId"));
            Assert.That(options["FaqId"][0].Binding, Is.EqualTo(new InheritBinding("faqs", null)));
        });
    }

    [Test]
    public void GetOptions_SameTypeFromTwoAncestors_IsOfferedOnce()
    {
        var options = _provider.GetOptions(typeof(InheritTopicWidgetConfig), [FaqItem, FaqItem with { NodeId = Guid.NewGuid() }, ConfiguredPage]);

        Assert.That(options["FaqId"].Count(o => o.Binding.Relation == null), Is.EqualTo(1));
    }

    [Test]
    public void GetOptions_AncestorWithoutConfigurationType_OffersNothing()
    {
        var options = _provider.GetOptions(typeof(InheritTopicWidgetConfig),
            [new WidgetAncestor(WidgetContextFrameKind.Item, Guid.NewGuid(), "Plain", null)]);

        Assert.That(options, Is.Empty);
    }

    [Test]
    public void GetOptions_UnregisteredSubjectType_KeepsItsKey()
    {
        var unregistered = new HandlerRegistryStub([]);
        var provider = new WidgetInheritOptionsProvider(_ancestry, _widgets, new ContentRelationRegistry(unregistered), unregistered, _contentRelations);

        var options = provider.GetOptions(typeof(InheritTopicWidgetConfig), [FaqItem]);

        Assert.That(Flat(options["FaqId"]), Is.EqualTo(new[] { ("faq", (string?)null, "faq") }));
    }

    [Test]
    public void GetOptions_PublishedRegistrationNames_WinOverHandlerNames()
    {
        var names = Substitute.For<IContentTypeRegistrationService>();
        names.GetPublishedByKey().Returns(new Dictionary<string, ContentTypeRegistrationDTO>(StringComparer.OrdinalIgnoreCase)
        {
            ["faqs"] = new() { ContentTypeKey = "faqs", DisplayName = "Question" }
        });
        var provider = new WidgetInheritOptionsProvider(_ancestry, _widgets, _relations, _handlers, _contentRelations, names);

        var options = provider.GetOptions(typeof(InheritTopicWidgetConfig), [FaqItem]);

        Assert.That(options["TopicId"][0].Label, Is.EqualTo("Question › Topics"));
    }

    [Test]
    public async Task GetOptionsAsync_UsesTheItemsAncestry()
    {
        var item = Guid.NewGuid();
        var zone = Guid.NewGuid();
        _ancestry.GetAncestorsAsync(item, zone, Arg.Any<CancellationToken>()).Returns([FaqItem]);

        var options = await _provider.GetOptionsAsync("Topic", item, zone);

        Assert.That(options.Keys, Is.EquivalentTo(new[] { "TopicId", "TopicIds", "FaqId" }));
    }

    [Test]
    public async Task GetOptionsAsync_HopOverTheParentsConfiguredItem_ListsItsCurrentTargets()
    {
        var faq = Guid.NewGuid();
        var general = Guid.NewGuid();
        var billing = Guid.NewGuid();
        var gone = Guid.NewGuid();
        var parent = FaqItem with { Subjects = [new WidgetContextSubject(faq, "faq", "ContainerFaqId")] };
        _ancestry.GetAncestorsAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns([parent]);
        _contentRelations.GetCurrentDraftTargetsAsync(faq, "TopicIds", Arg.Any<CancellationToken>()).Returns([general, gone, billing]);
        _contentRelations.GetNodesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, RelationNode>
        {
            [general] = new(general, "faqtopics", "General"),
            [billing] = new(billing, "faqtopics", "Billing")
        });

        var options = await _provider.GetOptionsAsync("Topic", null, Guid.NewGuid());

        var topics = options["TopicId"];
        Assert.Multiple(() =>
        {
            Assert.That(topics[0].Items, Is.EqualTo(new[] { new WidgetInheritItem(general, "General"), new WidgetInheritItem(billing, "Billing") }));
            Assert.That(topics[1].Items, Is.Empty, "the parent's FAQ has no FaqTopicId");
            Assert.That(options["FaqId"].Single(o => o.Binding.Relation == null).Items, Is.Empty, "the subject itself lists nothing");
        });
    }

    [Test]
    public async Task GetOptionsAsync_ParentWithoutAConfiguredItem_ListsNoItems()
    {
        _ancestry.GetAncestorsAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns([FaqItem with { Subjects = [new WidgetContextSubject(Guid.NewGuid(), null)] }]);

        var options = await _provider.GetOptionsAsync("Topic", Guid.NewGuid(), null);

        Assert.That(options.Values.SelectMany(o => o).All(o => o.Items.Count == 0), Is.True);
        await _contentRelations.DidNotReceive().GetCurrentDraftTargetsAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetOptionsAsync_UnknownWidget_OrNoRelationFields_IsEmpty_WithoutReadingAncestry()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await _provider.GetOptionsAsync("Missing", Guid.NewGuid(), null), Is.Empty);
            Assert.That(await _provider.GetOptionsAsync("Plain", Guid.NewGuid(), null), Is.Empty);
        });
        await _ancestry.DidNotReceive().GetAncestorsAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }
}
