using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>An item's creator, draft state and containment parents, read from current drafts.</summary>
[TestFixture]
public class ContentAncestryTests
{
    private string _db = null!;
    private readonly Guid _creator = Guid.NewGuid();

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    /// <summary>Adds a node with one current draft per variant, each pointing at <paramref name="parents"/>.</summary>
    private Guid Node(Guid? id = null, ContentVersionState state = ContentVersionState.Draft, (string Culture, Guid[] Parents)[]? drafts = null,
        params Guid[] parents)
    {
        var nodeId = id ?? Guid.NewGuid();
        using var db = TestContexts.Cms(_db);
        db.Add(new ContentNode { Id = nodeId, ContentTypeKey = "pages", CreatedBy = _creator });
        foreach (var (culture, targets) in drafts ?? [(string.Empty, parents)])
        {
            var version = new ContentVersion { Id = Guid.NewGuid(), NodeId = nodeId, Culture = culture, State = state, IsCurrentDraft = true };
            db.Add(version);
            var ordinal = 0;
            foreach (var target in targets)
                db.Add(new ContentRelation
                {
                    Id = Guid.NewGuid(), SourceVersionId = version.Id, TargetNodeId = target, Kind = RelationKind.Containment, Name = $"P{ordinal++}",
                });
        }
        // An old version's parent is never read.
        var old = new ContentVersion { Id = Guid.NewGuid(), NodeId = nodeId, State = ContentVersionState.Archived };
        db.Add(old);
        db.Add(new ContentRelation { Id = Guid.NewGuid(), SourceVersionId = old.Id, TargetNodeId = Guid.NewGuid(), Kind = RelationKind.Containment });
        db.SaveChanges();
        return nodeId;
    }

    private ContentAncestry Ancestry() => new(TestContexts.Cms(_db));

    [Test]
    public async Task DescribeAsync_ReadsTheCurrentDraftsAuthor()
    {
        var author = Guid.NewGuid();
        var item = Node();
        using (var db = TestContexts.Cms(_db))
        {
            db.Set<ContentVersion>().Single(v => v.NodeId == item && v.IsCurrentDraft).CreatedBy = author;
            db.SaveChanges();
        }

        var facts = await Ancestry().DescribeAsync(item, ContentVariant.Default);

        Assert.That(facts.Author, Is.EqualTo(author.ToString()));
    }

    [Test]
    public async Task DescribeAsync_ASystemDraft_HasNoAuthor()
        => Assert.That((await Ancestry().DescribeAsync(Node(), ContentVariant.Default)).Author, Is.Null);

    [Test]
    public async Task DescribeAsync_ReadsTheCreatorStateAndParentsNearestFirst()
    {
        var page = Node();
        var zone = Node(parents: page);
        var item = Node(state: ContentVersionState.InReview, parents: zone);

        var facts = await Ancestry().DescribeAsync(item, ContentVariant.Default);

        Assert.That(facts, Is.EqualTo(new ContentItemFacts(_creator.ToString(), ContentVersionState.InReview, [zone, page]))
            .Using<ContentItemFacts>((a, b) => a.CreatedBy == b.CreatedBy && a.State == b.State && a.Ancestors.SequenceEqual(b.Ancestors)));
    }

    [Test]
    public async Task DescribeAsync_TheVariantsDraft_ElseTheDefaults_ElseNoState()
    {
        var fr = Node(state: ContentVersionState.Approved, drafts: [("fr", []), (string.Empty, [])]);
        var onlyFr = Node(drafts: [("fr", [])]);

        Assert.Multiple(async () =>
        {
            Assert.That((await Ancestry().DescribeAsync(fr, new ContentVariant("fr", null))).State, Is.EqualTo(ContentVersionState.Approved));
            Assert.That((await Ancestry().DescribeAsync(fr, new ContentVariant("es", null))).State, Is.EqualTo(ContentVersionState.Approved));
            Assert.That((await Ancestry().DescribeAsync(onlyFr, new ContentVariant("es", null))).State, Is.Null);
            Assert.That(await Ancestry().DescribeAsync(Guid.NewGuid(), ContentVariant.Default), Is.SameAs(ContentItemFacts.None));
        });
    }

    [Test]
    public async Task AncestorsAsync_PrefersTheDefaultVariantsParents_AndOrdersSeveralByName()
    {
        var a = Node();
        var b = Node();
        var c = Node();
        var item = Node(drafts: [("fr", [c]), (string.Empty, [b, a])]);

        Assert.That(await Ancestry().AncestorsAsync(item), Is.EqualTo(new[] { b, a }));
    }

    [Test]
    public async Task AncestorsAsync_StopsAtACycle_AndAtTheMaximumDepth()
    {
        var first = Guid.NewGuid();
        var second = Node(parents: first);
        Node(first, parents: second);
        var chain = new List<Guid> { Node() };
        for (var i = 0; i < ContentAncestry.MaxDepth + 2; i++)
            chain.Add(Node(parents: chain[^1]));

        Assert.Multiple(async () =>
        {
            Assert.That(await Ancestry().AncestorsAsync(first), Is.EqualTo(new[] { second }));
            Assert.That(await Ancestry().AncestorsAsync(chain[^1]), Has.Count.EqualTo(ContentAncestry.MaxDepth));
            Assert.That(await Ancestry().AncestorsAsync(Guid.NewGuid()), Is.Empty);
        });
    }

    [Test]
    public async Task DescribeManyAsync_ReadsEveryKnownItemTogether_AndLeavesOutUnknownOnes()
    {
        var page = Node();
        var zone = Node(parents: page);
        var item = Node(state: ContentVersionState.Published, parents: zone);
        var unknown = Guid.NewGuid();

        var facts = await Ancestry().DescribeManyAsync([item, zone, item, unknown], ContentVariant.Default);

        Assert.Multiple(() =>
        {
            Assert.That(facts.Keys, Is.EquivalentTo(new[] { item, zone }));
            Assert.That(facts[item].Ancestors, Is.EqualTo(new[] { zone, page }));
            Assert.That(facts[item].State, Is.EqualTo(ContentVersionState.Published));
            Assert.That(facts[zone].Ancestors, Is.EqualTo(new[] { page }));
            Assert.That(facts[zone].CreatedBy, Is.EqualTo(_creator.ToString()));
        });
    }

    [Test]
    public async Task DescribeManyAsync_NoKnownItem_IsEmpty()
        => Assert.That(await Ancestry().DescribeManyAsync([Guid.NewGuid()], ContentVariant.Default), Is.Empty);

    [Test]
    public async Task DescendantsAsync_ReadsEveryLevelOnce_ThroughCurrentDraftsOnly()
    {
        var root = Node();
        var child = Node(parents: root);
        var grandchild = Node(parents: child);
        var other = Node();
        var otherChild = Node(parents: other);
        // A translation's parent counts too; the old version's parent (added by Node) never does.
        var translated = Node(drafts: [("fr", [root])]);

        Assert.Multiple(async () =>
        {
            Assert.That(await Ancestry().DescendantsAsync([root]), Is.EquivalentTo(new[] { child, grandchild, translated }));
            Assert.That(await Ancestry().DescendantsAsync([root, child, other]), Is.EquivalentTo(new[] { grandchild, translated, otherChild }));
            Assert.That(await Ancestry().DescendantsAsync([]), Is.Empty);
        });
    }

    [Test]
    public async Task DescendantsAsync_StopsAtACycle_AndAtTheMaximumDepth()
    {
        var first = Guid.NewGuid();
        var second = Node(parents: first);
        Node(first, parents: second);
        var chain = new List<Guid> { Node() };
        for (var i = 0; i < ContentAncestry.MaxDepth + 2; i++)
            chain.Add(Node(parents: chain[^1]));

        Assert.Multiple(async () =>
        {
            Assert.That(await Ancestry().DescendantsAsync([first]), Is.EqualTo(new[] { second }));
            Assert.That(await Ancestry().DescendantsAsync([chain[0]]), Has.Count.EqualTo(ContentAncestry.MaxDepth));
        });
    }

    [Test]
    public void ManyReads_Null_Throw()
    {
        Assert.That(() => Ancestry().DescribeManyAsync(null!, ContentVariant.Default), Throws.ArgumentNullException);
        Assert.That(() => Ancestry().DescendantsAsync(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new ContentAncestry(null!), Throws.ArgumentNullException);
}
