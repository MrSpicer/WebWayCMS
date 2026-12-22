using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Tests.Lifecycle;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>A type's filter, built once per request from the rules, for reads, buttons and presence.</summary>
[TestFixture]
public class ContentPermissionFiltersTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly PermissionSubject Editor =
        new(UserId.ToString(), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Editor" }, true, false);

    private string _db = null!;
    private IPermissionService _permissions = null!;
    private ContentVariantScope _variants = null!;
    private List<PermissionRuleDTO> _rules = null!;
    private PermissionSubject? _subject;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _rules = [];
        _subject = Editor;
        _variants = new ContentVariantScope();
        _permissions = Substitute.For<IPermissionService>();
        _permissions.EvaluatorAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new PermissionEvaluator(_subject, new PermissionRuleSet(_rules), null, null));
    }

    private static PermissionRuleDTO Rule(string permission, PermissionEffect effect = PermissionEffect.Allow, Guid? node = null,
        PermissionItemCoverage coverage = PermissionItemCoverage.ItemAndDescendants, bool own = false, ContentVersionState? state = null,
        string role = "Editor")
        => new()
        {
            Id = Guid.NewGuid(), RoleName = role, Permission = permission, Effect = effect,
            TargetKind = node == null ? PermissionTargetKind.Everything : PermissionTargetKind.Item,
            NodeId = node, Coverage = coverage, OwnContentOnly = own, VersionState = state,
        };

    /// <summary>A node of <paramref name="type"/> with a current draft in <paramref name="state"/>, contained by <paramref name="parent"/>.</summary>
    private Guid Node(string type = "pages", Guid? parent = null, ContentVersionState state = ContentVersionState.Draft,
        Guid? createdBy = null, string culture = "")
    {
        var id = Guid.NewGuid();
        using var db = TestContexts.Cms(_db);
        db.Add(new ContentNode { Id = id, ContentTypeKey = type, CreatedBy = createdBy });
        var version = new ContentVersion { Id = Guid.NewGuid(), NodeId = id, State = state, IsCurrentDraft = true, Culture = culture };
        db.Add(version);
        if (parent is { } p)
            db.Add(new ContentRelation { Id = Guid.NewGuid(), SourceVersionId = version.Id, TargetNodeId = p, Kind = RelationKind.Containment, Name = "Parent" });
        db.SaveChanges();
        return id;
    }

    private ContentPermissionFilters Filters(CmsDbContext? context = null)
    {
        context ??= TestContexts.Cms(_db);
        return new ContentPermissionFilters(context, _permissions, new ContentAncestry(context), _variants);
    }

    [Test]
    public async Task ForReadsAsync_FiltersOnlyInsideUse_AndScopesNest()
    {
        var filters = Filters();

        Assert.That(await filters.ForReadsAsync("pages"), Is.SameAs(ContentPermissionFilter.All));
        var outer = filters.Use();
        var inner = filters.Use();
        inner.Dispose();
        inner.Dispose();
        Assert.That(filters.IsActive, Is.True, "the outer scope is still open; a second dispose of the inner one changes nothing");
        Assert.That((await filters.ForReadsAsync("pages")).AllowsAll, Is.False);
        outer.Dispose();
        Assert.Multiple(async () =>
        {
            Assert.That(filters.IsActive, Is.False);
            Assert.That(await filters.ForReadsAsync("pages"), Is.SameAs(ContentPermissionFilter.All));
        });
    }

    [Test]
    public async Task ForReadsAsync_InsideAGatedAction_FiltersNothing()
    {
        await using var context = TestContexts.Cms(_db);
        var filters = Filters(context);
        var lifecycle = new LifecycleHarness(context).Lifecycle;
        using var _ = filters.Use();

        var inside = await lifecycle.RunAsSystemAsync(
            new ContentOperation(ContentLifecycleAction.Save, "pages", null),
            async ct => await filters.ForReadsAsync("pages", ct),
            _ => null!);

        Assert.That(inside, Is.SameAs(ContentPermissionFilter.All));
    }

    [Test]
    public async Task ForAsync_TheSystemOrASystemAdmin_IsUnrestricted()
    {
        _subject = null;
        Assert.That(await Filters().ForAsync("pages", ContentPermissions.Edit), Is.SameAs(ContentPermissionFilter.All));
        _subject = Editor with { IsSystemAdmin = true };
        Assert.That(await Filters().ForAsync("pages", ContentPermissions.Edit), Is.SameAs(ContentPermissionFilter.All));
    }

    [Test]
    public async Task ForAsync_GrantsFromTheTypesRules_BuiltOncePerTypePermissionAndVariant()
    {
        _rules.Add(Rule(ContentPermissions.Edit, state: ContentVersionState.Draft));
        _rules.Add(Rule(ContentPermissions.Edit, own: true, state: ContentVersionState.Published));
        _rules.Add(Rule(ContentPermissions.Edit, PermissionEffect.Deny, own: true, state: ContentVersionState.Archived));
        _rules.Add(Rule(ContentPermissions.Edit, state: ContentVersionState.Archived, role: "Signed-in users"));
        var filters = Filters();

        var edit = await filters.ForAsync("pages", ContentPermissions.Edit);
        var again = await filters.ForAsync("pages", ContentPermissions.Edit);
        using var _ = _variants.Use(new ContentVariant("fr", null));
        var french = await filters.ForAsync("pages", ContentPermissions.Edit);

        Assert.Multiple(() =>
        {
            Assert.That(edit.AllowsAll, Is.False);
            Assert.That(edit.UserId, Is.EqualTo(UserId));
            Assert.That(edit.Grants, Is.EquivalentTo(new[]
            {
                new ContentPermissionGrant(ContentVersionState.Draft, null),
                new ContentPermissionGrant(ContentVersionState.Published, true),
                new ContentPermissionGrant(ContentVersionState.Archived, false),
            }));
            Assert.That(edit.DecidedItems, Is.Empty);
            Assert.That(again, Is.SameAs(edit));
            Assert.That(french, Is.Not.SameAs(edit));
        });
    }

    [Test]
    public async Task ForAsync_AUserWithoutAnId_GetsNoOwnGrants()
    {
        _subject = Editor with { UserId = null };
        _rules.Add(Rule(ContentPermissions.Edit, own: true));
        _rules.Add(Rule(ContentPermissions.Edit, state: ContentVersionState.Draft));

        var filter = await Filters().ForAsync("pages", ContentPermissions.Edit);

        Assert.Multiple(() =>
        {
            Assert.That(filter.UserId, Is.Null);
            Assert.That(filter.Grants, Is.EqualTo(new[] { new ContentPermissionGrant(ContentVersionState.Draft, false) }));
        });
    }

    [Test]
    public async Task ForAsync_ItemRules_DecideTheirItemsAndDescendantsOfTheType()
    {
        var root = Node();
        var child = Node(parent: root, state: ContentVersionState.Published);
        var faq = Node("faqs", parent: root);
        var only = Node();
        var onlyChild = Node(parent: only);
        var under = Node();
        var underChild = Node(parent: under);
        _rules.Add(Rule(ContentPermissions.View, node: root));
        _rules.Add(Rule(ContentPermissions.View, PermissionEffect.Deny, node: child, coverage: PermissionItemCoverage.Item));
        _rules.Add(Rule(ContentPermissions.All, PermissionEffect.Deny, node: only, coverage: PermissionItemCoverage.Item));
        _rules.Add(Rule(ContentPermissions.View, PermissionEffect.Deny, node: under, coverage: PermissionItemCoverage.Descendants));
        _rules.Add(Rule(ContentPermissions.Edit, node: onlyChild));

        var filter = await Filters().ForAsync("pages", ContentPermissions.View);

        Assert.Multiple(() =>
        {
            Assert.That(filter.DecidedItems, Is.EquivalentTo(new[] { root, child, only, underChild }), "the faq is another type; onlyChild has no view rule");
            Assert.That(filter.AllowedItems, Is.EquivalentTo(new[] { root }));
            Assert.That(filter.AllowsWithoutFacts(onlyChild), Is.Null, "published is public, so it depends on the state");
            Assert.That(filter.AllowsWithoutFacts(faq), Is.Null);
        });
    }

    [Test]
    public async Task ForAsync_WalksThePermissionsItemRulesOnce_ForEveryType()
    {
        var root = Node();
        var faq = Node("faqs", parent: root);
        _rules.Add(Rule(ContentPermissions.View, PermissionEffect.Deny, node: root));
        var context = TestContexts.Cms(_db);
        var ancestry = Substitute.For<IContentAncestry>();
        ancestry.DescendantsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([faq]);
        ancestry.DescribeManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<IReadOnlyCollection<Guid>>().ToDictionary(id => id, _ => new ContentItemFacts(null, ContentVersionState.Draft, [root])));
        var filters = new ContentPermissionFilters(context, _permissions, ancestry, _variants);

        var pages = await filters.ForAsync("pages", ContentPermissions.View);
        var faqs = await filters.ForAsync("faqs", ContentPermissions.View);

        Assert.Multiple(() =>
        {
            Assert.That(pages.DecidedItems, Is.EquivalentTo(new[] { root }));
            Assert.That(faqs.DecidedItems, Is.EquivalentTo(new[] { faq }));
        });
        await ancestry.Received(1).DescendantsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AllowsAsync_AsksForFactsOnlyWhenNeeded()
    {
        var mine = Node(createdBy: UserId);
        var theirs = Node(createdBy: Guid.NewGuid());
        var french = Node(state: ContentVersionState.Published, culture: "fr");
        _rules.Add(Rule(ContentPermissions.Delete, own: true));
        var filters = Filters();

        Assert.Multiple(async () =>
        {
            Assert.That(await filters.AllowsAsync("pages", ContentPermissions.Delete, mine), Is.True);
            Assert.That(await filters.AllowsAsync("pages", ContentPermissions.Delete, theirs), Is.False);
            Assert.That(await filters.AllowsAsync("pages", ContentPermissions.Delete, Guid.NewGuid()), Is.False, "an unknown item");
            Assert.That(await filters.AllowsAsync("pages", ContentPermissions.View, french), Is.False, "no draft in the default variant");
        });

        _rules.Clear();
        _rules.Add(Rule(ContentPermissions.Delete));
        Assert.That(await Filters().AllowsAsync("pages", ContentPermissions.Delete, Guid.NewGuid()), Is.True, "every state: no lookup");
    }

    [Test]
    public async Task AllowedAsync_DecidesItemsOfEveryType_InTheVariantElseTheDefault()
    {
        var page = Node();
        var faq = Node("faqs", state: ContentVersionState.Published);
        var frenchOnly = Node(state: ContentVersionState.Published, culture: "fr");
        var typeless = Node(string.Empty, state: ContentVersionState.Published);
        var filters = Filters();

        Assert.That(await filters.AllowedAsync(ContentPermissions.View, [page, faq, frenchOnly, typeless, Guid.NewGuid()]),
            Is.EquivalentTo(new[] { faq }), "published is public; a draft is not; the French version is not the default's");
        using var _ = _variants.Use(new ContentVariant("fr", null));
        Assert.That(await filters.AllowedAsync(ContentPermissions.View, [frenchOnly, faq]), Is.EquivalentTo(new[] { frenchOnly, faq }));
    }

    [Test]
    public async Task ReadPredicateAsync_CombinesEachTypesFilter_OrNullWhenNothingIsFiltered()
    {
        Node();
        var faq = Node("faqs", state: ContentVersionState.Published);
        var filters = Filters();

        Assert.That(await filters.ReadPredicateAsync(["pages", "faqs"]), Is.Null, "outside a filtered scope");
        using var _ = filters.Use();
        var predicate = (await filters.ReadPredicateAsync(["Pages", "faqs", " ", "pages"]))!;
        await using var db = TestContexts.Cms(_db);

        Assert.That(db.Set<ContentVersion>().Where(predicate).Select(v => v.NodeId).ToList(), Is.EquivalentTo(new[] { faq }));
        _subject = null;
        Assert.That(await Filters().ReadPredicateAsync(["pages"]), Is.Null, "the system");
    }

    [Test]
    public void NullArguments_Throw()
    {
        var context = TestContexts.Cms(_db);
        var ancestry = new ContentAncestry(context);
        var filters = Filters();
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentPermissionFilters(null!, _permissions, ancestry, _variants), Throws.ArgumentNullException);
            Assert.That(() => new ContentPermissionFilters(context, null!, ancestry, _variants), Throws.ArgumentNullException);
            Assert.That(() => new ContentPermissionFilters(context, _permissions, null!, _variants), Throws.ArgumentNullException);
            Assert.That(() => new ContentPermissionFilters(context, _permissions, ancestry, null!), Throws.ArgumentNullException);
            Assert.That(() => filters.ForReadsAsync(" "), Throws.ArgumentException);
            Assert.That(() => filters.ForAsync(" ", ContentPermissions.View), Throws.ArgumentException);
            Assert.That(() => filters.ForAsync("pages", " "), Throws.ArgumentException);
            Assert.That(() => filters.AllowedAsync(" ", []), Throws.ArgumentException);
            Assert.That(() => filters.AllowedAsync(ContentPermissions.View, null!), Throws.ArgumentNullException);
            Assert.That(() => filters.ReadPredicateAsync(null!), Throws.ArgumentNullException);
        });
    }
}
