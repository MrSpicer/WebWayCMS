using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Redaction;

namespace WebWayCMS.Data.Tests.Redaction;

[TestFixture]
public class RedactionRouteRewriterTests
{
    private const string Derived = "{\"RouteContentType\":\"Page\",\"RouteMode\":\"Derived\"}";
    private const string Explicit = "{\"RouteContentType\":\"Page\",\"RouteMode\":\"Explicit\"}";
    private static readonly Guid Site = Guid.NewGuid();

    private CmsDbContext _ctx = null!;
    private ICMSRouteService _routes = null!;
    private List<CMSRouteDTO> _rows = null!;
    private Dictionary<Guid, CMSRouteDTO> _saved = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = SiteContexts.Cms(TestContexts.NewDb(), Site);
        _rows = [];
        _saved = [];
        _routes = Substitute.For<ICMSRouteService>();
        _routes.GetAllRoutesAsync(Arg.Any<CancellationToken>()).Returns(_ => _rows);
        _routes.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var row = call.Arg<CMSRouteDTO>();
            _saved[row.Id] = row;
            return (true, (string?)null, row);
        });
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private async Task<ContentNode> PageAsync(ContentNode? parent = null, bool published = true)
    {
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages", SiteId = Site };
        var version = new ContentVersion
        {
            Id = Guid.NewGuid(), NodeId = node.Id, Node = node, VersionNumber = 1, Title = "t", Slug = "s",
            State = published ? ContentVersionState.Published : ContentVersionState.Draft, IsCurrentDraft = !published,
            CreatedUtc = DateTime.UtcNow, ChangeSetId = Guid.NewGuid(),
        };
        if (parent != null)
            version.Relations = [new ContentRelation { Id = Guid.NewGuid(), SourceVersionId = version.Id, Name = "ParentNodeId", Kind = RelationKind.Containment, TargetNodeId = parent.Id }];
        _ctx.AddRange(node, version);
        await _ctx.SaveChangesAsync();
        return node;
    }

    private CMSRouteDTO Row(Guid? owner, string pattern, string tokens = Derived, string culture = "", Guid? routeNode = null, string? navigation = null)
    {
        var row = new CMSRouteDTO
        {
            Id = Guid.NewGuid(), OwningContentNodeId = owner, Pattern = pattern, DataTokensJson = tokens, Culture = culture,
            RouteNodeId = routeNode ?? Guid.NewGuid(), NavigationName = navigation, SiteId = Site,
        };
        _rows.Add(row);
        return row;
    }

    private CMSRouteDTO WidgetRow(Guid page, string pattern, Guid? item = null, string culture = "")
    {
        var row = Row(item ?? Guid.NewGuid(), pattern, $"{{\"ParentPageNodeId\":\"{page}\"}}", culture);
        row.RouteNodeId = null;
        return row;
    }

    private Task<string?> RedactAsync(ContentNode node, string replacement = "Anon")
        => new RedactionRouteRewriter(_ctx, _routes).RewriteAsync(node, "john", replacement, CancellationToken.None);

    private string PatternOf(CMSRouteDTO row) => _saved.TryGetValue(row.Id, out var saved) ? saved.Pattern : row.Pattern;

    [Test]
    public async Task RewriteAsync_UnrelatedRowsWithTheText_AreNeverTouched()
    {
        var page = await PageAsync();
        var other = await PageAsync();
        var own = Row(page.Id, "/john", navigation: "John");
        Row(other.Id, "/john-smith", navigation: "John Smith");
        Row(other.Id, "/john/smith", Explicit);
        Row(null, "/john/manual");
        WidgetRow(other.Id, "/john/smith/{slug}");

        var refused = await RedactAsync(page);

        Assert.Multiple(() =>
        {
            Assert.That(refused, Is.Null);
            Assert.That(_saved.Keys, Is.EquivalentTo(new[] { own.Id }));
            Assert.That(_saved[own.Id].Pattern, Is.EqualTo("/anon"));
            Assert.That(_saved[own.Id].NavigationName, Is.EqualTo("Anon"));
        });
    }

    [Test]
    public async Task RewriteAsync_MovesDescendantsAndWidgetsUnderTheItem()
    {
        var page = await PageAsync();
        var child = await PageAsync(page);
        var grandchild = await PageAsync(child);
        Row(page.Id, "/team/john");
        var childRow = Row(child.Id, "/team/john/john-junior", navigation: "John Junior");
        var alias = Row(child.Id, "/team/john/alias", Explicit);
        var grandchildRow = Row(grandchild.Id, "/team/john/john-junior/toys");
        var widget = WidgetRow(page.Id, "/team/john/{slug}");
        var childWidget = WidgetRow(child.Id, "/team/john/john-junior/{slug}");

        await RedactAsync(page);

        Assert.Multiple(() =>
        {
            // The child's own slug and link text are its own content.
            Assert.That(PatternOf(childRow), Is.EqualTo("/team/anon/john-junior"));
            Assert.That(_saved[childRow.Id].NavigationName, Is.EqualTo("John Junior"));
            Assert.That(PatternOf(grandchildRow), Is.EqualTo("/team/anon/john-junior/toys"));
            Assert.That(PatternOf(widget), Is.EqualTo("/team/anon/{slug}"));
            Assert.That(PatternOf(childWidget), Is.EqualTo("/team/anon/john-junior/{slug}"));
            Assert.That(_saved.Keys, Does.Not.Contain(alias.Id));
        });
    }

    [Test]
    public async Task RewriteAsync_DerivedRow_KeepsTheParentsPartOfTheUrl()
    {
        var page = await PageAsync();
        var row = Row(page.Id, "/john/john-junior");

        await RedactAsync(page, "Jane Q.");

        Assert.That(PatternOf(row), Is.EqualTo("/john/jane-q-junior"));
    }

    [Test]
    public async Task RewriteAsync_TextOnlyInTheParentsPart_SavesNothing()
    {
        var page = await PageAsync();
        Row(page.Id, "/john/about");

        await RedactAsync(page);

        Assert.That(_saved, Is.Empty);
    }

    [Test]
    public async Task RewriteAsync_TechnicalJson_IsLeftAlone()
    {
        var page = await PageAsync();
        var row = Row(page.Id, "/john", "{\"RouteContentType\":\"John\",\"RouteMode\":\"Derived\"}");
        row.DefaultsJson = "{\"controller\":\"JohnPage\"}";
        row.ConstraintsJson = "{\"slug\":\"john\"}";

        await RedactAsync(page);

        Assert.Multiple(() =>
        {
            Assert.That(_saved[row.Id].Pattern, Is.EqualTo("/anon"));
            Assert.That(_saved[row.Id].DefaultsJson, Is.EqualTo(row.DefaultsJson));
            Assert.That(_saved[row.Id].ConstraintsJson, Is.EqualTo(row.ConstraintsJson));
            Assert.That(_saved[row.Id].DataTokensJson, Is.EqualTo(row.DataTokensJson));
        });
    }

    [Test]
    public async Task RewriteAsync_ExplicitRoute_MovesButTheDerivedChildrenStay()
    {
        var page = await PageAsync();
        var child = await PageAsync(page);
        Row(page.Id, "/about");
        var alias = Row(page.Id, "/john/about", Explicit);
        var childRow = Row(child.Id, "/about/team");

        await RedactAsync(page);

        Assert.Multiple(() =>
        {
            Assert.That(PatternOf(alias), Is.EqualTo("/anon/about"));
            Assert.That(_saved.Keys, Does.Not.Contain(childRow.Id));
        });
    }

    [Test]
    public async Task RewriteAsync_Cultures_FollowTheirOwnUrlElseTheDefaultOne()
    {
        var page = await PageAsync();
        var child = await PageAsync(page);
        Row(page.Id, "/john");
        Row(page.Id, "/jean", culture: "fr");
        var french = Row(child.Id, "/jean/equipe", culture: "fr");
        var spanish = Row(child.Id, "/john/equipo", culture: "es");

        await RedactAsync(page);

        Assert.Multiple(() =>
        {
            Assert.That(_saved.Keys, Does.Not.Contain(french.Id));
            Assert.That(PatternOf(spanish), Is.EqualTo("/anon/equipo"));
        });
    }

    [Test]
    public async Task RewriteAsync_UnpublishedPageBetween_AndALoop_StillMoveTheRest()
    {
        var page = await PageAsync();
        var middle = await PageAsync(page, published: false);
        var leaf = await PageAsync(middle);
        var loop = _ctx.ChangeTracker.Entries<ContentVersion>().Single(e => e.Entity.NodeId == page.Id).Entity;
        _ctx.Add(new ContentVersion
        {
            Id = Guid.NewGuid(), NodeId = page.Id, Node = loop.Node, VersionNumber = 2, IsCurrentDraft = true, Title = "t", Slug = "s",
            CreatedUtc = DateTime.UtcNow, ChangeSetId = Guid.NewGuid(),
            Relations = [new ContentRelation { Id = Guid.NewGuid(), Name = "ParentNodeId", Kind = RelationKind.Containment, TargetNodeId = leaf.Id }],
        });
        await _ctx.SaveChangesAsync();
        Row(page.Id, "/john");
        var leafRow = Row(leaf.Id, "/john/leaf");

        await RedactAsync(page);

        Assert.That(PatternOf(leafRow), Is.EqualTo("/anon/leaf"));
    }

    [Test]
    public async Task RewriteAsync_RouteItem_ChangesItsLinkTextAndExplicitPattern_NotADerivedUrl()
    {
        var page = await PageAsync();
        var route = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "routes", SiteId = Site };
        var derived = Row(page.Id, "/john", routeNode: route.Id, navigation: "John");
        var alias = Row(page.Id, "/john-alias", Explicit, routeNode: route.Id);
        var unowned = Row(null, "/john-unowned", routeNode: route.Id);

        await RedactAsync(route);

        Assert.Multiple(() =>
        {
            Assert.That(_saved.Keys, Does.Not.Contain(unowned.Id));
            Assert.That(_saved[derived.Id].Pattern, Is.EqualTo("/john"));
            Assert.That(_saved[derived.Id].NavigationName, Is.EqualTo("Anon"));
            Assert.That(PatternOf(alias), Is.EqualTo("/anon-alias"));
        });
    }

    [Test]
    public async Task RewriteAsync_Widget_KeepsThePagesUrl()
    {
        var page = await PageAsync();
        var item = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "contentzoneitems", SiteId = Site };
        Row(page.Id, "/john");
        var row = WidgetRow(page.Id, "/john/john-news/{slug}", item.Id);
        var orphan = WidgetRow(Guid.NewGuid(), "/john-old/{slug}", item.Id);

        await RedactAsync(item);

        Assert.Multiple(() =>
        {
            Assert.That(PatternOf(row), Is.EqualTo("/john/anon-news/{slug}"));
            Assert.That(PatternOf(orphan), Is.EqualTo("/anon-old/{slug}"));
        });
    }

    [Test]
    public async Task RewriteAsync_WithTheRealRouteService_StoresTheMovedRows()
    {
        var page = await PageAsync();
        var child = await PageAsync(page);
        var other = await PageAsync();
        _ctx.AddRange(Row(page.Id, "/john"), Row(child.Id, "/john/child"), Row(other.Id, "/john-smith"));
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        var routes = new CMSRouteService(_ctx, Substitute.For<ICMSRouteRegistry>());

        var refused = await new RedactionRouteRewriter(_ctx, routes).RewriteAsync(page, "john", "Anon", CancellationToken.None);

        _ctx.ChangeTracker.Clear();
        Assert.Multiple(async () =>
        {
            Assert.That(refused, Is.Null);
            Assert.That((await routes.GetAllRoutesAsync()).Select(r => r.Pattern),
                Is.EquivalentTo(new[] { "/anon", "/anon/child", "/john-smith" }));
        });
    }

    [TestCase("own")]
    [TestCase("widget")]
    [TestCase("child")]
    public async Task RewriteAsync_ARefusedRow_IsReported(string which)
    {
        var page = await PageAsync();
        var child = await PageAsync(page);
        var rows = new Dictionary<string, CMSRouteDTO>
        {
            ["own"] = Row(page.Id, "/john"),
            ["widget"] = WidgetRow(page.Id, "/john/{slug}"),
            ["child"] = Row(child.Id, "/john/child"),
        };
        var id = rows[which].Id;
        _routes.UpsertAsync(Arg.Is<CMSRouteDTO>(r => r.Id == id), Arg.Any<CancellationToken>())
            .Returns((false, which == "own" ? null : "in use", null));

        var refused = await RedactAsync(page);

        Assert.That(refused, Is.EqualTo(which == "own" ? "A route pattern could not be updated." : "in use"));
    }
}
