using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>A type's filter, as a predicate and for one item in memory.</summary>
[TestFixture]
public class ContentPermissionFilterTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Allowed = Guid.NewGuid();
    private static readonly Guid Denied = Guid.NewGuid();

    private static ContentVersion Version(ContentVersionState state, Guid? createdBy, Guid? node = null, string type = "pages")
    {
        var id = node ?? Guid.NewGuid();
        return new ContentVersion { NodeId = id, State = state, Node = new ContentNode { Id = id, ContentTypeKey = type, CreatedBy = createdBy } };
    }

    private static readonly ContentPermissionFilter Mixed = new(false,
        [new(ContentVersionState.Published, null), new(ContentVersionState.Draft, true), new(ContentVersionState.Archived, false)],
        User, [Allowed], [Allowed, Denied]);

    [Test]
    public void All_AllowsEverything_AndHasNoPredicate()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ContentPermissionFilter.All.AllowsAll, Is.True);
            Assert.That(ContentPermissionFilter.All.VersionPredicate(), Is.Null);
            Assert.That(ContentPermissionFilter.All.PredicateFor<ContentBlockDTO>(), Is.Null);
            Assert.That(ContentPermissionFilter.All.AllowsWithoutFacts(Denied), Is.True);
            Assert.That(ContentPermissionFilter.All.Allows(Denied, ContentVersionState.Draft, null), Is.True);
        });
    }

    [Test]
    public void VersionPredicate_GrantsByStateAndCreator_ItemRulesFirst()
    {
        var predicate = Mixed.VersionPredicate()!.Compile();

        Assert.Multiple(() =>
        {
            Assert.That(predicate(Version(ContentVersionState.Published, Other)), Is.True, "published, anyone's");
            Assert.That(predicate(Version(ContentVersionState.Draft, User)), Is.True, "own draft");
            Assert.That(predicate(Version(ContentVersionState.Draft, Other)), Is.False, "another's draft");
            Assert.That(predicate(Version(ContentVersionState.Archived, Other)), Is.True, "another's archive");
            Assert.That(predicate(Version(ContentVersionState.Archived, null)), Is.True, "the system's archive");
            Assert.That(predicate(Version(ContentVersionState.Archived, User)), Is.False, "own archive");
            Assert.That(predicate(Version(ContentVersionState.InReview, User)), Is.False, "no grant");
            Assert.That(predicate(Version(ContentVersionState.InReview, User, Allowed)), Is.True, "an item rule allows");
            Assert.That(predicate(Version(ContentVersionState.Published, Other, Denied)), Is.False, "an item rule denies");
        });
    }

    [Test]
    public void VersionPredicate_NoItemRulesAndNoGrants_MatchesNothing()
    {
        var predicate = new ContentPermissionFilter(false, [], User, [], []).VersionPredicate()!.Compile();

        Assert.That(predicate(Version(ContentVersionState.Published, User)), Is.False);
    }

    [Test]
    public void PredicateFor_AppliesToTheRowsVersion()
    {
        var predicate = Mixed.PredicateFor<ContentBlockDTO>()!.Compile();

        Assert.Multiple(() =>
        {
            Assert.That(predicate(new ContentBlockDTO { Version = Version(ContentVersionState.Published, Other) }), Is.True);
            Assert.That(predicate(new ContentBlockDTO { Version = Version(ContentVersionState.Draft, Other) }), Is.False);
        });
    }

    [Test]
    public void OfType_MatchesOnlyTheTypesAllowedVersions()
    {
        var mixed = Mixed.OfType("pages").Compile();
        var all = ContentPermissionFilter.All.OfType("pages").Compile();

        Assert.Multiple(() =>
        {
            Assert.That(mixed(Version(ContentVersionState.Published, Other)), Is.True);
            Assert.That(mixed(Version(ContentVersionState.Published, Other, type: "Pages")), Is.True, "the key, whatever its case");
            Assert.That(mixed(Version(ContentVersionState.Draft, Other)), Is.False);
            Assert.That(mixed(Version(ContentVersionState.Published, Other, type: "faqs")), Is.False);
            Assert.That(all(Version(ContentVersionState.Draft, Other)), Is.True);
            Assert.That(all(Version(ContentVersionState.Draft, Other, type: "faqs")), Is.False);
            Assert.That(() => Mixed.OfType(" "), Throws.ArgumentException);
        });
    }

    [Test]
    public void Allows_DecidesOneItemInMemory()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Mixed.Allows(Allowed, ContentVersionState.InReview, Other), Is.True);
            Assert.That(Mixed.Allows(Denied, ContentVersionState.Published, Other), Is.False);
            Assert.That(Mixed.Allows(Guid.NewGuid(), ContentVersionState.Draft, User), Is.True);
            Assert.That(Mixed.Allows(Guid.NewGuid(), ContentVersionState.Draft, Other), Is.False);
            Assert.That(Mixed.Allows(Guid.NewGuid(), ContentVersionState.Archived, null), Is.True);
            Assert.That(Mixed.Allows(Guid.NewGuid(), ContentVersionState.Archived, User), Is.False);
            Assert.That(Mixed.Allows(Guid.NewGuid(), ContentVersionState.Approved, User), Is.False);
        });
    }

    [Test]
    public void AllowsWithoutFacts_KnowsTheAnswer_OnlyWhenStateAndCreatorDoNotMatter()
    {
        var everyState = new ContentPermissionFilter(false,
            Enum.GetValues<ContentVersionState>().Select(s => new ContentPermissionGrant(s, null)).ToList(), User, [], []);
        var ownEverywhere = new ContentPermissionFilter(false,
            Enum.GetValues<ContentVersionState>().Select(s => new ContentPermissionGrant(s, true)).ToList(), User, [], []);
        var none = new ContentPermissionFilter(false, [], User, [], []);

        Assert.Multiple(() =>
        {
            Assert.That(Mixed.AllowsWithoutFacts(Allowed), Is.True);
            Assert.That(Mixed.AllowsWithoutFacts(Denied), Is.False);
            Assert.That(Mixed.AllowsWithoutFacts(Guid.NewGuid()), Is.Null);
            Assert.That(everyState.AllowsWithoutFacts(Guid.NewGuid()), Is.True);
            Assert.That(ownEverywhere.AllowsWithoutFacts(Guid.NewGuid()), Is.Null);
            Assert.That(none.AllowsWithoutFacts(Guid.NewGuid()), Is.False);
        });
    }
}
