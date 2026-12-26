using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Redaction;

namespace WebWayCMS.Data.Tests.Redaction;

[TestFixture]
public class ContentRedactionServiceTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private string _db = null!;
    private CmsDbContext _ctx = null!;
    private IContentTypeRegistry _types = null!;
    private IContentChangeRecorder _changes = null!;
    private ICMSRouteService _routes = null!;
    private List<IContentRedactionHook> _hooks = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _ctx = SiteContexts.Cms(_db, Site);
        _types = new ContentTypeRegistry([
            new ContentTypeDescriptor("pages", typeof(PageDTO)),
            new ContentTypeDescriptor("contentzoneitems", typeof(ContentZoneItemDTO)),
            new ContentTypeDescriptor("routes", typeof(RouteDTO)),
        ]);
        _changes = Substitute.For<IContentChangeRecorder>();
        _routes = Substitute.For<ICMSRouteService>();
        _routes.GetAllRoutesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _routes.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>())
            .Returns(call => (true, (string?)null, call.Arg<CMSRouteDTO>()));
        _hooks = [Substitute.For<IContentRedactionHook>()];
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private ContentRedactionService Service(IContentLifecycle? lifecycle = null, IContentActorContext? actors = null)
        => new(_ctx, _types, lifecycle ?? PassThroughContentLifecycle.Instance, _changes, _routes, _hooks, actors);

    private async Task<(ContentNode Node, PageDTO Page, PageDTO French)> SeedAsync()
    {
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages", SiteId = Site };
        var v1 = new ContentVersion
        {
            Id = Guid.NewGuid(), NodeId = node.Id, Node = node, VersionNumber = 1, State = ContentVersionState.Draft,
            IsCurrentDraft = true, Title = "John Doe", Slug = "john-doe", ChangeNote = "Edited John",
            CreatedUtc = DateTime.UtcNow, ChangeSetId = Guid.NewGuid(),
            CustomFields = [new CustomField { FieldName = "extra", TypeName = "string", Value = "{\"name\":\"John\"}" }],
            Relations = [new ContentRelation { Id = Guid.NewGuid(), Name = "Zone", Qualifier = "John slot", Kind = RelationKind.Owned }],
        };
        var v2 = new ContentVersion
        {
            Id = Guid.NewGuid(), NodeId = node.Id, Node = node, VersionNumber = 1, Culture = "fr", State = ContentVersionState.Archived,
            Title = "John en français", Slug = "john-fr", CreatedUtc = DateTime.UtcNow, ChangeSetId = Guid.NewGuid(),
        };
        v1.Relations[0].SourceVersionId = v1.Id;
        var page = new PageDTO { VersionId = v1.Id, Version = v1, ControllerName = "GenericPage", ViewName = "Default", ConfigurationJson = "{\"Title\":\"John\",\"nested\":[\"john\"]}" };
        var french = new PageDTO { VersionId = v2.Id, Version = v2, ControllerName = "GenericPage", ViewName = null, ConfigurationJson = "" };
        _ctx.AddRange(node, v1, page, v2, french);
        _ctx.Set<ContentSeedRecordDTO>().Add(new ContentSeedRecordDTO
        {
            SiteId = Site, SeedId = Guid.NewGuid(), Culture = string.Empty, Segment = string.Empty,
            ContentTypeKey = "pages", NodeId = node.Id, ContentHash = "h", Source = "s", AppliedUtc = DateTime.UtcNow,
        });
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        return (node, page, french);
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentRedactionService(null!, _types, PassThroughContentLifecycle.Instance, _changes, _routes), Throws.ArgumentNullException);
            Assert.That(() => new ContentRedactionService(_ctx, null!, PassThroughContentLifecycle.Instance, _changes, _routes), Throws.ArgumentNullException);
            Assert.That(() => new ContentRedactionService(_ctx, _types, null!, _changes, _routes), Throws.ArgumentNullException);
            Assert.That(() => new ContentRedactionService(_ctx, _types, PassThroughContentLifecycle.Instance, null!, _routes), Throws.ArgumentNullException);
            Assert.That(() => new ContentRedactionService(_ctx, _types, PassThroughContentLifecycle.Instance, _changes, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task RedactAsync_ValidatesInput()
    {
        var service = Service();
        Assert.That(async () => await service.RedactAsync("pages", Guid.NewGuid(), null!, "x"), Throws.ArgumentNullException);
        Assert.That(async () => await service.RedactAsync("pages", Guid.NewGuid(), "x", null!), Throws.ArgumentNullException);
        Assert.That(async () => await service.RedactAsync(" ", Guid.NewGuid(), "a", "b"), Throws.ArgumentException);
        Assert.That((await service.RedactAsync("pages", Guid.NewGuid(), " ", "b")).ErrorMessage, Is.EqualTo(ContentRedactionService.InvalidSearchMessage));
        Assert.That((await service.RedactAsync("pages", Guid.NewGuid(), new string('a', 501), "b")).ErrorMessage, Is.EqualTo(ContentRedactionService.InvalidSearchMessage));
        Assert.That((await service.RedactAsync("pages", Guid.NewGuid(), "a", new string('b', 501))).ErrorMessage, Is.EqualTo(ContentRedactionService.InvalidReplacementMessage));
        Assert.That((await service.RedactAsync("pages", Guid.NewGuid(), "a", "a")).ErrorMessage, Is.EqualTo(ContentRedactionService.SameTextMessage));
    }

    [Test]
    public async Task RedactAsync_UnknownOrWrongTypeOrNoDescriptorOrNonContent_Fails()
    {
        var service = Service();
        var (node, _, _) = await SeedAsync();
        var noDescriptor = new ContentTypeRegistry([]);

        Assert.That((await service.RedactAsync("pages", Guid.NewGuid(), "John", "Anon")).ErrorMessage, Is.EqualTo(ContentRedactionService.NotFoundMessage));
        Assert.That((await service.RedactAsync("other", node.Id, "John", "Anon")).ErrorMessage, Is.EqualTo(ContentRedactionService.NotFoundMessage));
        Assert.That((await new ContentRedactionService(_ctx, noDescriptor, PassThroughContentLifecycle.Instance, _changes, _routes).RedactAsync("pages", node.Id, "John", "Anon")).ErrorMessage, Is.EqualTo(ContentRedactionService.NoVersionsMessage));
    }

    [Test]
    public async Task RedactAsync_NoVersionsForNode_Fails()
    {
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages", SiteId = Site };
        _ctx.Add(node);
        await _ctx.SaveChangesAsync();

        var result = await Service().RedactAsync("pages", node.Id, "John", "Anon");

        Assert.That(result.ErrorMessage, Is.EqualTo(ContentRedactionService.NoVersionsMessage));
    }

    [Test]
    public async Task RedactAsync_RewritesEveryVersionAndField_AndMarksSeedAndRoutes()
    {
        var (node, _, _) = await SeedAsync();
        var route = new CMSRouteDTO
        {
            Id = Guid.NewGuid(), Pattern = "john-doe", NavigationName = "John Doe", OwningContentNodeId = node.Id, SiteId = Site,
            Culture = string.Empty, DefaultsJson = "{}", ConstraintsJson = "{}", DataTokensJson = "{}",
        };
        var unchanged = new CMSRouteDTO { Id = Guid.NewGuid(), Pattern = "other", SiteId = Site, Culture = string.Empty, DefaultsJson = "{}", ConstraintsJson = "{}", DataTokensJson = "{}" };
        _routes.GetAllRoutesAsync(Arg.Any<CancellationToken>()).Returns([route, unchanged]);
        var actorId = Guid.NewGuid();
        var actor = Substitute.For<IContentActorContext>();
        actor.Current.Returns(new ContentActor(actorId, null, false));

        var result = await Service(actors: actor).RedactAsync("pages", node.Id, "John", "Anon");

        _ctx.ChangeTracker.Clear();
        var v1 = await _ctx.Set<ContentVersion>().IgnoreQueryFilters().FirstAsync(v => v.NodeId == node.Id && v.Culture == string.Empty);
        var v2 = await _ctx.Set<ContentVersion>().IgnoreQueryFilters().FirstAsync(v => v.NodeId == node.Id && v.Culture == "fr");
        var page = await _ctx.Set<PageDTO>().FirstAsync(p => p.VersionId == v1.Id);
        var seed = await _ctx.Set<ContentSeedRecordDTO>().FirstAsync(s => s.NodeId == node.Id);
        Assert.That(result.Success, Is.True);
        Assert.That(result.VersionsChanged, Is.EqualTo(2));
        Assert.That(result.OccurrencesReplaced, Is.GreaterThan(0));
        Assert.That(v1.Title, Is.EqualTo("Anon Doe"));
        Assert.That(v1.Slug, Is.EqualTo("anon-doe"));
        Assert.That(v1.ChangeNote, Is.EqualTo("Edited Anon"));
        Assert.That(v1.CustomFields[0].Value, Is.EqualTo("{\"name\":\"Anon\"}"));
        Assert.That(v1.Relations[0].Qualifier, Is.EqualTo("Anon slot"));
        Assert.That(v2.Title, Is.EqualTo("Anon en français"));
        Assert.That(v2.Slug, Is.EqualTo("anon-fr"));
        Assert.That(page.ControllerName, Is.EqualTo("GenericPage"));
        Assert.That(page.ConfigurationJson, Does.Contain("Anon"));
        Assert.That(seed.RedactedUtc, Is.Not.Null);
        await _hooks[0].Received(1).RedactAsync(node.Id, Arg.Any<IReadOnlyCollection<Guid>>(), "John", "Anon", Arg.Any<CancellationToken>());
        await _routes.Received(1).UpsertAsync(Arg.Is<CMSRouteDTO>(r => r.Pattern == "anon-doe" && r.NavigationName == "Anon Doe"), Arg.Any<CancellationToken>());
        await _changes.Received(2).RecordAsync(Arg.Any<ContentChange>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RedactAsync_RouteItemDto_RewritesPlainStringsAndHandlesANullOne()
    {
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "routes", SiteId = Site };
        var version = new ContentVersion
        {
            Id = Guid.NewGuid(), NodeId = node.Id, Node = node, VersionNumber = 1, IsCurrentDraft = true,
            Title = "Route", Slug = "route", CreatedUtc = DateTime.UtcNow, ChangeSetId = Guid.NewGuid(),
        };
        var route = new RouteDTO { VersionId = version.Id, Version = version, Mode = RouteMode.Explicit, Pattern = "John-path", NavigationName = null };
        _ctx.AddRange(node, version, route);
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();

        var result = await Service().RedactAsync("routes", node.Id, "John", "Anon");

        _ctx.ChangeTracker.Clear();
        var row = await _ctx.Set<RouteDTO>().FirstAsync(r => r.VersionId == version.Id);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(row.Pattern, Is.EqualTo("Anon-path"));
            Assert.That(row.NavigationName, Is.Null);
        });
    }

    private async Task<ContentNode> OwnedAsync(ContentNode page, string type, IVersionedContent content, string title)
    {
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type, SiteId = Site };
        content.Version = new ContentVersion
        {
            Id = Guid.NewGuid(), NodeId = node.Id, Node = node, VersionNumber = 1, IsCurrentDraft = true, Title = title,
            Slug = "s", CreatedUtc = DateTime.UtcNow, ChangeSetId = Guid.NewGuid(),
        };
        content.VersionId = content.Version.Id;
        var source = await _ctx.Set<ContentVersion>().FirstAsync(v => v.NodeId == page.Id && v.Culture == string.Empty);
        _ctx.AddRange(node, content.Version, content);
        _ctx.Add(new ContentRelation { Id = Guid.NewGuid(), SourceVersionId = source.Id, TargetNodeId = node.Id, Name = "RouteIds", Kind = RelationKind.Owned });
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        return node;
    }

    [TestCase("[redacted]", "/redacted-path")]
    [TestCase("Jane_Q", "/Jane_Q-path")]
    public async Task RedactAsync_Page_TakesItsRouteItemsAlong_ButNoOtherOwnedItem(string replacement, string pattern)
    {
        var (page, _, _) = await SeedAsync();
        var route = await OwnedAsync(page, "routes", new RouteDTO { Mode = RouteMode.Explicit, Pattern = "/john-path", NavigationName = "John" }, "John's route");
        var other = await OwnedAsync(page, "contentzoneitems", new ContentZoneItemDTO(), "John's widget");

        var result = await Service().RedactAsync("pages", page.Id, "John", replacement);

        _ctx.ChangeTracker.Clear();
        var item = await _ctx.Set<RouteDTO>().Include(r => r.Version).SingleAsync(r => r.Version.NodeId == route.Id);
        Assert.Multiple(async () =>
        {
            Assert.That(result.VersionsChanged, Is.EqualTo(3));
            Assert.That(item.NavigationName, Is.EqualTo(replacement));
            Assert.That(item.Pattern, Is.EqualTo(pattern), "stays a usable URL");
            Assert.That(item.Version.Title, Is.EqualTo($"{replacement}'s route"));
            Assert.That((await _ctx.Set<ContentVersion>().SingleAsync(v => v.NodeId == other.Id)).Title, Is.EqualTo("John's widget"));
        });
        await _hooks[0].Received(1).RedactAsync(
            page.Id, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(item.VersionId)), "John", replacement, Arg.Any<CancellationToken>());
        await _changes.Received(1).RecordAsync(
            Arg.Is<ContentChange>(c => c.NodeId == route.Id && c.ContentTypeKey == "routes" && c.VersionId == item.VersionId), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RedactAsync_PublishedText_EvictsThePublicCaches()
    {
        var store = Substitute.For<ICacheGenerationStore>();
        store.BumpAsync(Arg.Any<CancellationToken>()).Returns((true, 1L, null));
        var db = TestContexts.NewDb();
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages", SiteId = Site };
        await using (var seed = SiteContexts.Cms(db, Site))
        {
            var version = new ContentVersion
            {
                Id = Guid.NewGuid(), NodeId = node.Id, Node = node, VersionNumber = 1, State = ContentVersionState.Published,
                Title = "John", Slug = "john", CreatedUtc = DateTime.UtcNow, ChangeSetId = Guid.NewGuid(),
            };
            seed.AddRange(node, version, new PageDTO { VersionId = version.Id, Version = version, ControllerName = "GenericPage" });
            await seed.SaveChangesAsync();
        }
        await using var context = SiteContexts.Cms(db, Site, new PublicContentChangeInterceptor(store, new CmsCacheGeneration()));
        var service = new ContentRedactionService(context, _types, PassThroughContentLifecycle.Instance, _changes, _routes);

        await service.RedactAsync("pages", node.Id, "Nobody", "Anon");
        await store.DidNotReceiveWithAnyArgs().BumpAsync(default);
        var result = await service.RedactAsync("pages", node.Id, "John", "Anon");

        Assert.That(result.ErrorMessage, Is.Null);
        await store.ReceivedWithAnyArgs().BumpAsync(default);
    }

    [Test]
    public async Task RedactAsync_NoMatches_IsANoOp()
    {
        var (node, _, _) = await SeedAsync();
        var result = await Service().RedactAsync("pages", node.Id, "Nobody", "Anon");

        _ctx.ChangeTracker.Clear();
        var seed = await _ctx.Set<ContentSeedRecordDTO>().FirstAsync(s => s.NodeId == node.Id);
        Assert.That(result.Success, Is.True);
        Assert.That(result.OccurrencesReplaced, Is.Zero);
        Assert.That(seed.RedactedUtc, Is.Null);
        await _hooks[0].DidNotReceiveWithAnyArgs().RedactAsync(default, default!, default!, default!, default);
        await _routes.DidNotReceiveWithAnyArgs().UpsertAsync(default!, default);
        await _changes.DidNotReceiveWithAnyArgs().RecordAsync(default!, default);
    }

    [Test]
    public async Task RedactAsync_RouteConflict_IsReportedAndRolledBack()
    {
        var (node, _, _) = await SeedAsync();
        _routes.GetAllRoutesAsync(Arg.Any<CancellationToken>()).Returns([new CMSRouteDTO { Id = Guid.NewGuid(), OwningContentNodeId = node.Id, Pattern = "john-doe", SiteId = Site }]);
        _routes.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>()).Returns((false, "This route pattern is already in use by another content item.", null));

        var result = await Service().RedactAsync("pages", node.Id, "John", "Anon");

        Assert.That(result.Success, Is.False);
        Assert.That(result.ErrorMessage, Does.Contain("already in use"));
    }

    [Test]
    public async Task RedactAsync_ConflictOnTheItemsOwnRoute_IsReported()
    {
        var (node, _, _) = await SeedAsync();
        _routes.GetAllRoutesAsync(Arg.Any<CancellationToken>()).Returns([new CMSRouteDTO { Id = Guid.NewGuid(), OwningContentNodeId = node.Id, Pattern = "/john-doe", SiteId = Site }]);
        _routes.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>()).Returns((false, "This route pattern is already in use by another content item.", null));

        var result = await Service().RedactAsync("pages", node.Id, "John", "Anon");

        Assert.That(result.Success, Is.False);
        Assert.That(result.ErrorMessage, Does.Contain("already in use"));
        await _hooks[0].DidNotReceiveWithAnyArgs().RedactAsync(default, default!, default!, default!, default);
    }

    [Test]
    public async Task RedactAsync_DeniedByLifecycle_IsReturned()
    {
        var (node, _, _) = await SeedAsync();
        var result = await Service(new DenyLifecycle("You are not allowed to redact this content.")).RedactAsync("pages", node.Id, "John", "Anon");

        Assert.That(result.Success, Is.False);
        Assert.That(result.ErrorMessage, Is.EqualTo("You are not allowed to redact this content."));
    }

    private sealed class DenyLifecycle(string reason) : IContentLifecycle
    {
        public Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
            => Task.FromResult(ContentGuardDecision.Deny(reason));

        public Task<T> RunAsync<T>(ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
            => Task.FromResult(denied(reason));

        public Task<T> RunAsSystemAsync<T>(ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
            => Task.FromResult(denied(reason));
    }
}
