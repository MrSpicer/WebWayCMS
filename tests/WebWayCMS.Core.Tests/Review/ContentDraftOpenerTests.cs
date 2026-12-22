using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Review;

namespace WebWayCMS.Core.Tests.Review;

[TestFixture]
public class ContentDraftOpenerTests
{
    private CmsDbContext _ctx = null!;
    private IContentReviewPolicy _review = null!;
    private IContentWriteHandler _pages = null!;
    private IServiceProvider _services = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new CmsDbContext(new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .Options);
        _review = Substitute.For<IContentReviewPolicy>();
        _review.RequiresApproval("pages").Returns(true);
        _pages = Substitute.For<IContentWriteHandler>();
        _pages.ContentType.Returns("pages");
        _services = new ServiceCollection()
            .AddSingleton<IContentWriteHandlerRegistry>(new ContentWriteHandlerRegistry([_pages]))
            .BuildServiceProvider();
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private Guid Node(string type)
    {
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type };
        _ctx.Add(node);
        _ctx.SaveChanges();
        return node.Id;
    }

    private ContentDraftOpener Opener() => new(_ctx, _review, _services);

    [Test]
    public async Task OpenAsync_ATypeNeedingApproval_OpensThroughItsHandler()
    {
        var page = Node("pages");

        await Opener().OpenAsync(page, "Added Text to Main");

        await _pages.Received(1).OpenDraftForReviewAsync(page, "Added Text to Main", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task OpenAsync_ATypeNeedingNoApproval_AnUnknownNode_OrNoHandler_OpensNothing()
    {
        _review.RequiresApproval("pagelayouts").Returns(true);

        await Opener().OpenAsync(Node("articles"), "n");
        await Opener().OpenAsync(Guid.NewGuid(), "n");
        await Opener().OpenAsync(Node("pagelayouts"), "n");

        await _pages.DidNotReceiveWithAnyArgs().OpenDraftForReviewAsync(default, default!);
    }

    [Test]
    public void Constructor_NullArguments_Throw()
        => Assert.Multiple(() =>
        {
            Assert.That(() => new ContentDraftOpener(null!, _review, _services), Throws.ArgumentNullException);
            Assert.That(() => new ContentDraftOpener(_ctx, null!, _services), Throws.ArgumentNullException);
            Assert.That(() => new ContentDraftOpener(_ctx, _review, null!), Throws.ArgumentNullException);
        });
}
