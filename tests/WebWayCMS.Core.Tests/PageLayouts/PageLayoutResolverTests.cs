using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Pages;

namespace WebWayCMS.Core.Tests.PageLayouts;

[TestFixture]
public class PageLayoutResolverTests
{
    private static readonly Guid SiteId = Guid.NewGuid();

    private IContentStore<PageLayoutDTO> _store = null!;
    private ISiteContext _siteContext = null!;
    private ISiteService _sites = null!;
    private List<PageLayoutDTO> _layouts = null!;

    [SetUp]
    public void SetUp()
    {
        _layouts = [];
        _store = Substitute.For<IContentStore<PageLayoutDTO>>();
        _store.GetAllAsync(Arg.Any<CancellationToken>()).Returns(_ => _layouts);
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(SiteId);
        _sites = Substitute.For<ISiteService>();
    }

    private PageLayoutResolver NewResolver() => new(_store, _siteContext, _sites);

    private PageLayoutDTO AddLayout(string viewName, DateTime? created = null, Guid? nodeId = null)
    {
        var id = nodeId ?? Guid.NewGuid();
        var layout = new PageLayoutDTO
        {
            ViewName = viewName,
            Version = new ContentVersion { NodeId = id, Node = new ContentNode { Id = id, CreatedUtc = created ?? DateTime.UtcNow } }
        };
        _layouts.Add(layout);
        return layout;
    }

    private void SiteDefault(Guid? layoutNodeId)
        => _sites.GetAsync(SiteId, Arg.Any<CancellationToken>())
            .Returns(new SiteInfo(SiteId, "Site", true, [], layoutNodeId));

    private sealed class Config : PageConfiguration;

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageLayoutResolver(null!, _siteContext, _sites), Throws.ArgumentNullException);
            Assert.That(() => new PageLayoutResolver(_store, null!, _sites), Throws.ArgumentNullException);
            Assert.That(() => new PageLayoutResolver(_store, _siteContext, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ResolveForPageAsync_ThePagesOwnReadableChoice_Wins()
    {
        var chosen = AddLayout("_LayoutWide");
        SiteDefault(AddLayout("_Layout").Version.NodeId);

        var result = await NewResolver().ResolveForPageAsync(null, new Config { PageLayoutNodeId = chosen.Version.NodeId });

        Assert.That(result, Is.EqualTo(new ResolvedPageLayout(chosen.Version.NodeId, "_LayoutWide")));
    }

    [Test]
    public async Task ResolveForPageAsync_NoUnreadableOrEmptyChoice_FallsBackToTheSiteDefault()
    {
        var siteDefault = AddLayout("_Layout");
        SiteDefault(siteDefault.Version.NodeId);
        var resolver = NewResolver();
        var expected = new ResolvedPageLayout(siteDefault.Version.NodeId, "_Layout");

        Assert.Multiple(async () =>
        {
            Assert.That(await resolver.ResolveForPageAsync(null, null), Is.EqualTo(expected), "no configuration");
            Assert.That(await resolver.ResolveForPageAsync(null, new object()), Is.EqualTo(expected), "not a PageConfiguration");
            Assert.That(await resolver.ResolveForPageAsync(null, new Config()), Is.EqualTo(expected), "no choice");
            Assert.That(await resolver.ResolveForPageAsync(null, new Config { PageLayoutNodeId = Guid.Empty }), Is.EqualTo(expected));
            Assert.That(await resolver.ResolveForPageAsync(null, new Config { PageLayoutNodeId = Guid.NewGuid() }), Is.EqualTo(expected),
                "unpublished or deleted choice");
        });
        await _sites.Received(1).GetAsync(SiteId, Arg.Any<CancellationToken>());
        await _store.Received(1).GetAllAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ResolveForPageAsync_NoSiteNoDefaultOrUnreadableDefault_ReturnsNull()
    {
        _siteContext.SiteId.Returns((Guid?)null);
        Assert.That(await NewResolver().ResolveForPageAsync(null, null), Is.Null, "no current site");

        _siteContext.SiteId.Returns(SiteId);
        Assert.That(await NewResolver().ResolveForPageAsync(null, null), Is.Null, "site unknown");

        SiteDefault(null);
        Assert.That(await NewResolver().ResolveForPageAsync(null, null), Is.Null, "no default");

        SiteDefault(Guid.NewGuid());
        Assert.That(await NewResolver().ResolveForPageAsync(null, null), Is.Null, "default not readable");
    }

    [Test]
    public async Task ResolveForPageAsync_IgnoresLayoutsWithoutAFile()
    {
        var blank = AddLayout(" ");

        Assert.That(await NewResolver().ResolveForPageAsync(null, new Config { PageLayoutNodeId = blank.Version.NodeId }), Is.Null);
    }

    [Test]
    public void ResolveForFileAsync_NullContext_Throws()
    {
        Assert.That(() => NewResolver().ResolveForFileAsync(null!, "_Layout"), Throws.ArgumentNullException);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public async Task ResolveForFileAsync_NoFileName_ReturnsNull(string? viewName)
    {
        AddLayout("_Layout");
        Assert.That(await NewResolver().ResolveForFileAsync(new DefaultHttpContext(), viewName!), Is.Null);
    }

    [Test]
    public async Task ResolveForFileAsync_TheRequestsOwnLayout_WhenItUsesTheFile()
    {
        var own = new ResolvedPageLayout(Guid.NewGuid(), "_LayoutAdmin");
        var http = new DefaultHttpContext();
        http.Items[ResolvedPageLayout.ItemKey] = own;

        Assert.That(await NewResolver().ResolveForFileAsync(http, "_layoutadmin"), Is.SameAs(own));
        await _store.DidNotReceive().GetAllAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ResolveForFileAsync_SiteDefault_WhenItUsesTheFile()
    {
        AddLayout("_Layout", DateTime.UtcNow.AddDays(-5));
        var siteDefault = AddLayout("_Layout", DateTime.UtcNow);
        SiteDefault(siteDefault.Version.NodeId);
        var http = new DefaultHttpContext();
        http.Items[ResolvedPageLayout.ItemKey] = new ResolvedPageLayout(Guid.NewGuid(), "_LayoutAdmin");

        var result = await NewResolver().ResolveForFileAsync(http, "_Layout");

        Assert.That(result!.NodeId, Is.EqualTo(siteDefault.Version.NodeId));
    }

    [Test]
    public async Task ResolveForFileAsync_OtherwiseTheOldestLayoutUsingTheFile_ThenById()
    {
        SiteDefault(AddLayout("_Layout").Version.NodeId);
        var created = DateTime.UtcNow.AddDays(-1);
        var low = new Guid("00000000-0000-0000-0000-000000000001");
        var high = new Guid("00000000-0000-0000-0000-000000000002");
        AddLayout("_LayoutAdmin", created, high);
        AddLayout("_LayoutAdmin", created, low);
        AddLayout("_LayoutAdmin", DateTime.UtcNow);

        var result = await NewResolver().ResolveForFileAsync(new DefaultHttpContext(), "_LayoutAdmin");

        Assert.That(result, Is.EqualTo(new ResolvedPageLayout(low, "_LayoutAdmin")));
    }

    [Test]
    public async Task ResolveForFileAsync_NoLayoutUsesTheFile_ReturnsNull()
    {
        AddLayout("_Layout");

        Assert.That(await NewResolver().ResolveForFileAsync(new DefaultHttpContext(), "_LayoutOther"), Is.Null);
    }
}
