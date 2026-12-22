using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests;

/// <summary>The store's read-context reads on the public site: narrowed to what the visitor may view, after the cache.</summary>
[TestFixture]
public class ContentStorePublicReadTests
{
    private string _db = null!;
    private IContentPermissionFilters _filters = null!;
    private Guid _refused;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _filters = Substitute.For<IContentPermissionFilters>();
        _filters.ForReadsAsync("contentblocks", Arg.Any<CancellationToken>()).Returns(ContentPermissionFilter.All);
        _filters.VisibleAsync("contentblocks", Arg.Any<IReadOnlyList<ContentBlockDTO>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<IReadOnlyList<ContentBlockDTO>>().Where(i => i.Version.NodeId != _refused).ToList());
    }

    private ContentStore<ContentBlockDTO> Store(CmsDbContext? context = null)
        => TestStore.Create<ContentBlockDTO>(context ?? TestContexts.Cms(_db), "contentblocks", ContentReadMode.Draft, readFilters: _filters);

    private async Task<Guid> DraftAsync(string slug)
    {
        var dto = new ContentBlockDTO { Content = slug, Version = new ContentVersion { Title = slug, Slug = slug, Node = new ContentNode() } };
        await Store().SaveDraftAsync(dto, null);
        return dto.Version.Node.Id;
    }

    [Test]
    public async Task ReadContextReads_OnThePublicSite_LeaveOutWhatTheVisitorMayNotView()
    {
        var shown = await DraftAsync("shown");
        _refused = await DraftAsync("hidden");
        _filters.IsPublic.Returns(true);
        var store = Store();

        Assert.Multiple(async () =>
        {
            Assert.That(await store.GetAsync(shown), Is.Not.Null);
            Assert.That(await store.GetAsync(_refused), Is.Null);
            Assert.That(await store.GetAsync(Guid.NewGuid()), Is.Null);
            Assert.That((await store.GetAllAsync()).Select(i => i.Version.NodeId), Is.EqualTo(new[] { shown }));
            Assert.That(await store.GetBySlugAsync("shown"), Is.Not.Null);
            Assert.That(await store.GetBySlugAsync("hidden"), Is.Null);
            Assert.That((await store.FindAsync(i => i.Content != "")).Select(i => i.Version.NodeId), Is.EqualTo(new[] { shown }));
            Assert.That(await store.FindRelatedAsync("Parent", shown), Is.Empty);
        });
    }

    [Test]
    public async Task ReadContextReads_OffThePublicSite_AreNotChecked()
    {
        _refused = await DraftAsync("hidden");
        var store = Store();

        Assert.Multiple(async () =>
        {
            Assert.That(await store.GetAsync(_refused), Is.Not.Null);
            Assert.That(await store.GetAllAsync(), Has.Count.EqualTo(1));
        });
        await _filters.DidNotReceiveWithAnyArgs().VisibleAsync<ContentBlockDTO>(default!, default!, default);
    }
}
