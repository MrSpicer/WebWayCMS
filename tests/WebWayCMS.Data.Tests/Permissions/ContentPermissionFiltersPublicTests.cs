using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Tests.Lifecycle;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>The public site's reads: each item read in the read context is decided with its own version's state and component.</summary>
[TestFixture]
public class ContentPermissionFiltersPublicTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly PermissionSubject Editor =
        new(UserId.ToString(), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Editor" }, true, false);

    private string _db = null!;
    private IPermissionService _permissions = null!;
    private List<PermissionRuleDTO> _rules = null!;
    private PermissionSubject? _subject;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _rules = [];
        _subject = PermissionSubject.Anonymous;
        _permissions = Substitute.For<IPermissionService>();
        _permissions.EvaluatorAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new PermissionEvaluator(_subject, new PermissionRuleSet(_rules), null, null));
        _permissions.EvaluatorAsync(Arg.Any<PermissionSubject>(), Arg.Any<CancellationToken>())
            .Returns(c => new PermissionEvaluator(c.Arg<PermissionSubject>(), new PermissionRuleSet(_rules), null, null));
    }

    private static PermissionRuleDTO Rule(PermissionEffect effect, PermissionTargetKind kind = PermissionTargetKind.Everything,
        string? key = null, Guid? node = null, PermissionItemCoverage coverage = PermissionItemCoverage.ItemAndDescendants,
        string role = PermissionHolders.Everyone, bool own = false)
        => new()
        {
            Id = Guid.NewGuid(), RoleName = role, Permission = ContentPermissions.View, Effect = effect,
            TargetKind = node == null ? kind : PermissionTargetKind.Item, TargetKey = key,
            NodeId = node, Coverage = coverage, OwnContentOnly = own,
        };

    /// <summary>A node with a current draft, contained by <paramref name="parent"/>.</summary>
    private Guid Node(Guid? parent = null, Guid? createdBy = null)
    {
        var id = Guid.NewGuid();
        using var db = TestContexts.Cms(_db);
        db.Add(new ContentNode { Id = id, ContentTypeKey = "pages", CreatedBy = createdBy });
        var version = new ContentVersion { Id = Guid.NewGuid(), NodeId = id, State = ContentVersionState.Draft, IsCurrentDraft = true };
        db.Add(version);
        if (parent is { } p)
            db.Add(new ContentRelation { Id = Guid.NewGuid(), SourceVersionId = version.Id, TargetNodeId = p, Kind = RelationKind.Containment, Name = "Parent" });
        db.SaveChanges();
        return id;
    }

    private static PageDTO Page(Guid node, ContentVersionState state = ContentVersionState.Published, string type = "GenericPage")
        => new() { Version = new ContentVersion { NodeId = node, State = state }, ControllerName = type };

    private ContentPermissionFilters Filters(CmsDbContext? context = null)
    {
        context ??= TestContexts.Cms(_db);
        return new ContentPermissionFilters(context, _permissions, new ContentAncestry(context), new ContentVariantScope());
    }

    [Test]
    public async Task VisibleAsync_OutsideThePublicScope_KeepsEverything()
    {
        _rules.Add(Rule(PermissionEffect.Deny));
        var filters = Filters();
        var page = Page(Node());

        var visible = await filters.VisibleAsync("pages", [page]);

        Assert.Multiple(() =>
        {
            Assert.That(filters.IsPublic, Is.False);
            Assert.That(visible, Is.EqualTo(new[] { page }));
            Assert.That(filters.WasRefused(page.Version.NodeId), Is.False);
        });
    }

    [Test]
    public async Task VisibleAsync_ForTheSystemOrASystemAdmin_KeepsEverything()
    {
        _rules.Add(Rule(PermissionEffect.Deny));
        var filters = Filters();
        using var _ = filters.UsePublic();
        var page = Page(Node(), ContentVersionState.Draft);

        _subject = null;
        var system = await filters.VisibleAsync("pages", [page]);
        _subject = Editor with { IsSystemAdmin = true };
        var admin = await filters.VisibleAsync("pages", [page]);

        Assert.Multiple(() =>
        {
            Assert.That(system, Is.EqualTo(new[] { page }));
            Assert.That(admin, Is.EqualTo(new[] { page }));
        });
    }

    [Test]
    public async Task VisibleAsync_InsideAGatedActionOrWithNothingRead_KeepsEverything()
    {
        _rules.Add(Rule(PermissionEffect.Deny));
        await using var context = TestContexts.Cms(_db);
        var filters = Filters(context);
        using var _ = filters.UsePublic();
        var page = Page(Node());

        var inside = await new LifecycleHarness(context).Lifecycle.RunAsSystemAsync(
            new ContentOperation(ContentLifecycleAction.Save, "pages", null),
            async ct => await filters.VisibleAsync("pages", [page], ct),
            _ => null!);
        var none = await filters.VisibleAsync<PageDTO>("pages", []);

        Assert.Multiple(() =>
        {
            Assert.That(inside, Is.EqualTo(new[] { page }));
            Assert.That(none, Is.Empty);
        });
    }

    [Test]
    public async Task VisibleAsync_AnAnonymousVisitor_SeesWhatIsPublished_UnlessARuleOnAParentDeniesIt()
    {
        var root = Node();
        var open = Page(Node());
        var draft = Page(Node(), ContentVersionState.Draft);
        var under = Page(Node(parent: root));
        _rules.Add(Rule(PermissionEffect.Deny, node: root, coverage: PermissionItemCoverage.Descendants));
        var filters = Filters();

        List<PageDTO> visible;
        using (filters.UsePublic())
        {
            Assert.That(filters.IsPublic, Is.True);
            visible = await filters.VisibleAsync("pages", [open, draft, under]);
        }

        Assert.Multiple(() =>
        {
            Assert.That(filters.IsPublic, Is.False);
            Assert.That(visible, Is.EqualTo(new[] { open }));
            Assert.That(filters.WasRefused(open.Version.NodeId), Is.False);
            Assert.That(filters.WasRefused(draft.Version.NodeId), Is.True);
            Assert.That(filters.WasRefused(under.Version.NodeId), Is.True);
        });
    }

    [Test]
    public async Task VisibleAsync_ARuleOnAComponent_HidesItsPagesAndWidgets()
    {
        _rules.Add(Rule(PermissionEffect.Deny, PermissionTargetKind.PageType, "Secret"));
        _rules.Add(Rule(PermissionEffect.Deny, PermissionTargetKind.Widget, "Hidden"));
        var filters = Filters();
        using var _ = filters.UsePublic();
        var page = Page(Node());
        var secret = Page(Node(), type: "Secret");
        var widget = new ContentZoneItemDTO { Version = new ContentVersion { NodeId = Node(), State = ContentVersionState.Published }, ComponentName = "Shown" };
        var hidden = widget with { Version = new ContentVersion { NodeId = Node(), State = ContentVersionState.Published }, ComponentName = "Hidden" };

        var pages = await filters.VisibleAsync("pages", [page, secret]);
        var widgets = await filters.VisibleAsync("contentzoneitems", [widget, hidden]);

        Assert.Multiple(() =>
        {
            Assert.That(pages, Is.EqualTo(new[] { page }));
            Assert.That(widgets.Select(w => w.ComponentName), Is.EqualTo(new[] { "Shown" }));
        });
    }

    [Test]
    public async Task VisibleAsync_ASignedInVisitor_IsDecidedWithEachItemsCreator()
    {
        _subject = Editor;
        var root = Node();
        _rules.Add(Rule(PermissionEffect.Allow, role: "Editor", own: true));
        _rules.Add(Rule(PermissionEffect.Allow, node: root, coverage: PermissionItemCoverage.Item, role: "Nobody"));
        var mine = Page(Node(createdBy: UserId), ContentVersionState.Draft);
        var theirs = Page(Node(createdBy: Guid.NewGuid()), ContentVersionState.Draft);
        var ownRoot = Page(root, ContentVersionState.Draft);
        var filters = Filters();
        using var _ = filters.UsePublic();

        var visible = await filters.VisibleAsync("pages", [mine, theirs, ownRoot]);

        Assert.That(visible, Is.EqualTo(new[] { mine }));
    }

    [Test]
    public async Task VisibleAsync_AnItemRuleForTheVisitor_IsDecidedWithTheItemsFacts()
    {
        _subject = Editor;
        var root = Node(createdBy: UserId);
        var child = Node(parent: root);
        _rules.Add(Rule(PermissionEffect.Allow, node: root, role: "Editor", own: true));
        var filters = Filters();
        using var _ = filters.UsePublic();

        var visible = await filters.VisibleAsync("pages",
            [Page(root, ContentVersionState.Draft), Page(child, ContentVersionState.Draft)]);

        Assert.That(visible.Select(p => p.Version.NodeId), Is.EqualTo(new[] { root }), "the child is not the Editor's own");
    }

    [Test]
    public async Task AnyVisibleToEveryoneAsync_AsksAsAnAnonymousVisitor_InAnyScope()
    {
        _subject = Editor;
        _rules.Add(Rule(PermissionEffect.Allow, role: "Editor"));
        var filters = Filters();
        var draft = Page(Node(), ContentVersionState.Draft);
        var published = Page(Node());

        Assert.Multiple(async () =>
        {
            Assert.That(await filters.AnyVisibleToEveryoneAsync<PageDTO>("pages", []), Is.False);
            Assert.That(await filters.AnyVisibleToEveryoneAsync("pages", [draft]), Is.False, "the Editor's rule is not the visitor's");
            Assert.That(await filters.AnyVisibleToEveryoneAsync("pages", [draft, published]), Is.True);
            Assert.That(filters.WasRefused(draft.Version.NodeId), Is.False);
        });
    }

    [Test]
    public async Task VisibleAsync_AfterAskingAsAnAnonymousVisitor_StillReadsTheUsersOwnItemRules()
    {
        _subject = Editor;
        var root = Node();
        var child = Page(Node(parent: root), ContentVersionState.Draft);
        _rules.Add(Rule(PermissionEffect.Allow, node: root, coverage: PermissionItemCoverage.Descendants, role: "Editor"));
        var filters = Filters();
        using var _ = filters.UsePublic();

        var everyone = await filters.AnyVisibleToEveryoneAsync("pages", [child]);
        var visible = await filters.VisibleAsync("pages", [child]);

        Assert.Multiple(() =>
        {
            Assert.That(everyone, Is.False);
            Assert.That(visible, Is.EqualTo(new[] { child }), "the Editor's rule on the parent decides the child");
        });
    }

    [Test]
    public void PublicReads_NullArguments_Throw()
    {
        var filters = Filters();
        Assert.Multiple(() =>
        {
            Assert.That(() => filters.VisibleAsync<PageDTO>(" ", []), Throws.ArgumentException);
            Assert.That(() => filters.VisibleAsync<PageDTO>("pages", null!), Throws.ArgumentNullException);
            Assert.That(() => filters.AnyVisibleToEveryoneAsync<PageDTO>(" ", []), Throws.ArgumentException);
            Assert.That(() => filters.AnyVisibleToEveryoneAsync<PageDTO>("pages", null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task VisibleAsync_InAnAdminRead_HidesWhatTheUserMayNotView_ByItsWidgetToo()
    {
        _subject = Editor;
        _rules.Add(Rule(PermissionEffect.Allow));
        _rules.Add(Rule(PermissionEffect.Deny, PermissionTargetKind.Widget, "Hidden"));
        var filters = Filters();
        var shown = new ContentZoneItemDTO { Version = new ContentVersion { NodeId = Node(), State = ContentVersionState.Draft }, ComponentName = "Shown" };
        var hidden = shown with { Version = new ContentVersion { NodeId = Node(), State = ContentVersionState.Draft }, ComponentName = "Hidden" };

        List<ContentZoneItemDTO> visible;
        using (filters.Use())
            visible = await filters.VisibleAsync("contentzoneitems", [shown, hidden]);

        Assert.That(visible.Select(w => w.ComponentName), Is.EqualTo(new[] { "Shown" }));
    }
}
