using System.Linq.Expressions;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests;

/// <summary>The dashboard counts and lists only the items the user may view.</summary>
[TestFixture]
public class ContentOverviewServicePermissionTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private string _db = null!;
    private IContentPermissionFilters _filters = null!;
    private IReadOnlyCollection<string>? _askedTypes;

    [SetUp]
    public async Task SetUp()
    {
        _db = TestContexts.NewDb();
        _filters = Substitute.For<IContentPermissionFilters>();
        Expression<Func<ContentVersion, bool>> pagesOnly = v => v.Node.ContentTypeKey == "pages";
        _filters.ReadPredicateAsync(Arg.Do<IReadOnlyCollection<string>>(t => _askedTypes = t), Arg.Any<CancellationToken>())
            .Returns(pagesOnly);
        await using var ctx = TestContexts.Cms(_db);
        foreach (var (type, culture) in new[] { ("pages", ""), ("articles", ""), ("pages", "fr"), ("articles", "fr") })
        {
            var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type, CreatedUtc = T0 };
            ctx.Add(node);
            ctx.Add(new ContentVersion
            {
                Id = Guid.NewGuid(), NodeId = node.Id, Node = node, VersionNumber = 1, Culture = culture,
                State = ContentVersionState.Draft, IsCurrentDraft = true, Title = type, CreatedUtc = T0,
            });
        }
        await ctx.SaveChangesAsync();
    }

    private ContentOverviewService Service(CmsDbContext? ctx = null) => new(ctx ?? TestContexts.Cms(_db), _filters);

    [Test]
    public async Task Counts_LeaveOutWhatTheUserMayNotView()
    {
        var counts = await Service().GetCountsByTypeAsync();
        Assert.That(_askedTypes, Is.EquivalentTo(new[] { "pages", "articles" }), "every stored type");
        var french = await Service().GetVariantCountsByTypeAsync(new ContentVariant("fr", null));

        Assert.Multiple(() =>
        {
            Assert.That(counts.Keys, Is.EqualTo(new[] { "pages" }));
            Assert.That(french.Keys, Is.EqualTo(new[] { "pages" }));
        });
    }

    [Test]
    public async Task RecentChanges_LeaveOutWhatTheUserMayNotView()
    {
        var recent = await Service().GetRecentlyChangedAsync(["pages", "articles"], 10);
        Assert.That(_askedTypes, Is.EquivalentTo(new[] { "pages", "articles" }), "the asked types");
        var french = await Service().GetRecentlyChangedInVariantAsync(new ContentVariant("fr", null), ["pages", "articles"], 10);

        Assert.Multiple(() =>
        {
            Assert.That(recent.Select(r => r.ContentTypeKey), Is.EqualTo(new[] { "pages", "pages" }), "every language's");
            Assert.That(french.Select(r => r.ContentTypeKey), Is.EqualTo(new[] { "pages" }));
        });
    }

    [Test]
    public async Task AFilterThatNarrowsNothing_CountsEverything()
    {
        _filters.ReadPredicateAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns((Expression<Func<ContentVersion, bool>>?)null);

        Assert.That((await Service().GetCountsByTypeAsync()).Keys, Is.EquivalentTo(new[] { "pages", "articles" }));
    }
}
