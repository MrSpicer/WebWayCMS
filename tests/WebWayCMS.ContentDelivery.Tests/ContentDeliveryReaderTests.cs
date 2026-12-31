using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentDelivery.Models;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;
using WebWayCMS.Services.ContentWriting;

using static WebWayCMS.ContentDelivery.Tests.TestContent;

namespace WebWayCMS.ContentDelivery.Tests;

[TestFixture]
public class ContentDeliveryReaderTests
{
    private sealed class OpenPage
    {
        public void Index() { }
    }

    private IPublishedContentReader _notes = null!;
    private IPublishedContentReader _pages = null!;
    private IContentWriteHandlerRegistry _handlers = null!;
    private IPageControllerRegistry _pageTypes = null!;
    private ISiteContext _site = null!;

    [SetUp]
    public void SetUp()
    {
        _notes = Substitute.For<IPublishedContentReader>();
        _pages = Substitute.For<IPublishedContentReader>();
        _handlers = Substitute.For<IContentWriteHandlerRegistry>();
        _handlers.GetHandler(Arg.Any<string>()).Returns((IContentWriteHandler?)null);
        var notes = Substitute.For<IContentWriteHandler>();
        notes.DisplayName.Returns("Note");
        notes.CreateEmptyUpsertViewModel().Returns(new NoteForm());
        _handlers.GetHandler("notes").Returns(notes);
        var pages = Substitute.For<IContentWriteHandler>();
        pages.DisplayName.Returns("Page");
        pages.CreateEmptyUpsertViewModel().Returns(new PageUpsertViewModel());
        _handlers.GetHandler("pages").Returns(pages);
        _pageTypes = Substitute.For<IPageControllerRegistry>();
        _pageTypes.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((PageControllerInfo?)null);
        _pageTypes.GetByNameAsync("Open", Arg.Any<CancellationToken>()).Returns(new PageControllerInfo { ControllerType = typeof(OpenPage) });
        _site = Substitute.For<ISiteContext>();
        _site.Cultures.Returns([new("en", true, 0), new("fr", false, 1)]);
    }

    private ContentDeliveryReader Reader(params PermissionRuleDTO[] denied)
    {
        var types = new ContentTypeRegistry(
        [
            new("notes", typeof(NoteDTO), null, null),
            new("bare", typeof(NoteDTO), "Bare thing", null),
            new("unnamed", typeof(NoteDTO), null, null),
            new("internal", typeof(NoteDTO), null, null) { IsDelivered = false },
            new("pages", typeof(PageDTO), null, null),
        ]);
        var services = new ServiceCollection();
        foreach (var key in new[] { "notes", "bare", "internal" })
            services.AddKeyedSingleton(key, _notes);
        services.AddKeyedSingleton("pages", _pages);
        var routes = Substitute.For<ICMSRouteRegistry>();
        routes.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns([]);
        return new ContentDeliveryReader(
            types, services.BuildServiceProvider(), new DeliveredFieldReader(_handlers, Access(denied)),
            new PageDeliveryRules(_pageTypes, routes, Options.Create(new AdminPathOptions())), _site);
    }

    private static PageDTO Page(string controller, string slug) => new()
    {
        ControllerName = controller, Version = new ContentVersion { NodeId = Guid.NewGuid(), Slug = slug, Title = controller },
    };

    [Test]
    public void GetTypes_ListsTheDeliveredTypes_WithTheFieldsTheyReturn()
    {
        var types = Reader().GetTypes();

        Assert.Multiple(() =>
        {
            Assert.That(types.Select(t => t.Type), Is.EqualTo(new[] { "bare", "notes", "pages", "unnamed" }));
            Assert.That(types.Select(t => t.DisplayName).Take(3), Is.EqualTo(new[] { "Bare thing", "Note", "Page" }));
            Assert.That(types[1].Fields, Is.EquivalentTo(new DeliveredField[]
            {
                new("body", "Body text", null, false), new("listId", "ListId", "lists", false), new("imageIds", "ImageIds", "images", true),
            }));
            Assert.That(types[2].Fields.Select(f => f.Name), Is.EquivalentTo(new[] { "parentNodeId", "controllerName", "viewName" }));
            Assert.That(types[0].Fields, Is.Empty);
        });
    }

    [Test]
    public async Task GetAsync_ReturnsTheFormsFieldsFromTheRow_AndNothingElse()
    {
        var (list, one, two) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var note = Note("Hello", "fr",
            new ContentRelation { Name = "ImageIds", TargetNodeId = two, Ordinal = 1 }, new ContentRelation { Name = "ImageIds", TargetNodeId = one },
            new ContentRelation { Name = "ListId", TargetNodeId = list });
        _notes.GetAsync(note.Version.NodeId, Arg.Any<CancellationToken>()).Returns(note);

        var item = await Reader().GetAsync("notes", note.Version.NodeId);

        Assert.Multiple(() =>
        {
            Assert.That((item!.Id, item.Type, item.Title, item.Slug, item.Culture), Is.EqualTo((note.Version.NodeId, "notes", "Hello", "hello", "fr")));
            Assert.That(item.PublishedUtc, Is.EqualTo(note.Version.PublishedUtc));
            Assert.That(item.Fields.Keys, Is.EquivalentTo(new[] { "body", "listId", "imageIds" }));
            Assert.That(item.Fields["body"], Is.EqualTo("Hello body"));
            Assert.That(item.Fields["listId"], Is.EqualTo(list));
            Assert.That(item.Fields["imageIds"], Is.EqualTo(new[] { one, two }));
        });
    }

    [Test]
    public async Task ReadAsync_TheDefaultVariant_IsInTheSitesDefaultLanguage_AndAnEmptyRelationIsNull()
    {
        var note = Note("Hello");
        _notes.GetAllAsync(Arg.Any<CancellationToken>()).Returns([note]);

        var item = (await Reader().ListAsync("notes", 0, 10))!.Items.Single();
        _site.Cultures.Returns([]);
        var single = (await Reader().ListAsync("notes", 0, 10))!.Items.Single();

        Assert.Multiple(() =>
        {
            Assert.That(item.Culture, Is.EqualTo("en"));
            Assert.That(single.Culture, Is.Empty);
            Assert.That(item.Fields["listId"], Is.Null);
        });
    }

    [Test]
    public async Task ADeniedField_IsLeftOut_AndADeniedTitleIsNull()
    {
        var note = Note("Hello");
        _notes.GetAllAsync(Arg.Any<CancellationToken>()).Returns([note]);

        var reader = Reader(DenyField("notes/body"), DenyField("notes/title"), DenyField("notes/slug"));
        var item = (await reader.ListAsync("notes", 0, 10))!.Items.Single();
        var bySlug = await reader.GetBySlugAsync("notes", "hello");

        Assert.Multiple(() =>
        {
            Assert.That(item.Fields.Keys, Is.EquivalentTo(new[] { "listId", "imageIds" }));
            Assert.That((item.Title, item.Slug), Is.EqualTo(((string?)null, (string?)null)));
            Assert.That(bySlug, Is.Null, "asking by slug must not tell that the hidden slug exists");
        });
    }

    [Test]
    public async Task ListAsync_CutsThePage_AndCountsAll()
    {
        _notes.GetAllAsync(Arg.Any<CancellationToken>()).Returns([Note("A"), Note("B"), Note("C")]);

        var list = await Reader().ListAsync("NOTES", 1, 1);

        Assert.Multiple(() =>
        {
            Assert.That(list!.Items.Select(i => i.Title), Is.EqualTo(new[] { "B" }));
            Assert.That((list.Skip, list.Take, list.Total), Is.EqualTo((1, 1, 3)));
        });
    }

    [Test]
    public async Task AHiddenItem_IsInNoList_NorItsCount_ButAnswersByIdAndSlug()
    {
        var hidden = Note("Hidden");
        hidden.Version.Node.IsHidden = true;
        _notes.GetAllAsync(Arg.Any<CancellationToken>()).Returns([hidden, Note("Shown")]);
        _notes.GetAsync(hidden.Version.NodeId, Arg.Any<CancellationToken>()).Returns(hidden);

        var list = await Reader().ListAsync("notes", 0, 10);

        Assert.That((list!.Items.Single().Title, list.Total), Is.EqualTo(((string?)"Shown", 1)));
        Assert.That((await Reader().GetAsync("notes", hidden.Version.NodeId))!.Title, Is.EqualTo("Hidden"));
        Assert.That((await Reader().GetBySlugAsync("notes", hidden.Version.Slug!))!.Title, Is.EqualTo("Hidden"));
    }

    [Test]
    public async Task GetBySlugAsync_IsTheNewestWithIt()
    {
        var newest = Note("Same");
        _notes.GetAllAsync(Arg.Any<CancellationToken>()).Returns([Note("Other"), newest, Note("Same")]);

        Assert.That((await Reader().GetBySlugAsync("notes", "SAME"))!.Id, Is.EqualTo(newest.Version.NodeId));
    }

    [TestCase("internal")]
    [TestCase("nope")]
    public async Task ATypeThatIsNotDelivered_IsNotThere(string type)
    {
        var reader = Reader();

        var answers = (await reader.ListAsync(type, 0, 10), await reader.GetAsync(type, Guid.NewGuid()), await reader.GetBySlugAsync(type, "a"));

        Assert.That(answers, Is.EqualTo(((DeliveredList?)null, (DeliveredItem?)null, (DeliveredItem?)null)));
        Assert.That(_notes.ReceivedCalls(), Is.Empty);
    }

    [Test]
    public async Task AnItemThatIsNotPublished_IsNotThere()
    {
        _notes.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((IVersionedContent?)null);

        Assert.That(await Reader().GetAsync("notes", Guid.NewGuid()), Is.Null);
    }

    [Test]
    public async Task APageThatNeedsASignIn_IsInNoAnswer()
    {
        var (open, hidden) = (Page("Open", "open"), Page("Admin", "users"));
        _pages.GetAllAsync(Arg.Any<CancellationToken>()).Returns([hidden, open]);
        _pages.GetAsync(hidden.Version.NodeId, Arg.Any<CancellationToken>()).Returns(hidden);
        var reader = Reader();

        var list = await reader.ListAsync("pages", 0, 10);
        var byId = await reader.GetAsync("pages", hidden.Version.NodeId);
        var bySlug = await reader.GetBySlugAsync("pages", "users");

        Assert.Multiple(() =>
        {
            Assert.That(list!.Items.Select(i => i.Id), Is.EqualTo(new[] { open.Version.NodeId }));
            Assert.That(list.Total, Is.EqualTo(1));
            Assert.That((byId, bySlug), Is.EqualTo(((DeliveredItem?)null, (DeliveredItem?)null)));
        });
    }

    [Test]
    public void Constructors_RequireTheirServices()
    {
        var types = Substitute.For<IContentTypeRegistry>();
        var services = Substitute.For<IServiceProvider>();
        var fields = new DeliveredFieldReader(_handlers, Access());
        var pages = new PageDeliveryRules(_pageTypes, Substitute.For<ICMSRouteRegistry>(), Options.Create(new AdminPathOptions()));
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentDeliveryReader(null!, services, fields, pages, _site), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryReader(types, null!, fields, pages, _site), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryReader(types, services, null!, pages, _site), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryReader(types, services, fields, null!, _site), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryReader(types, services, fields, pages, null!), Throws.ArgumentNullException);
            Assert.That(() => new DeliveredFieldReader(null!, Access()), Throws.ArgumentNullException);
            Assert.That(() => new DeliveredFieldReader(_handlers, null!), Throws.ArgumentNullException);
            Assert.That(() => new AnonymousFieldAccess(null!, Substitute.For<IContentAncestry>()), Throws.ArgumentNullException);
            Assert.That(() => new AnonymousFieldAccess(Substitute.For<IPermissionService>(), null!), Throws.ArgumentNullException);
        });
    }
}
