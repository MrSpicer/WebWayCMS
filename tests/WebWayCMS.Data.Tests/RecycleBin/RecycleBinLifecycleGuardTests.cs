using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.RecycleBin;

namespace WebWayCMS.Data.Tests.RecycleBin;

/// <summary>Nothing but a delete, a restore from the bin or a purge reaches an item in the recycle bin.</summary>
[TestFixture]
public class RecycleBinLifecycleGuardTests
{
    private CmsDbContext _ctx = null!;
    private Guid _binned;
    private Guid _live;

    [SetUp]
    public async Task SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        _binned = Guid.NewGuid();
        _live = Guid.NewGuid();
        _ctx.Set<ContentNode>().AddRange(
            new ContentNode { Id = _binned, ContentTypeKey = "pages", IsDeleted = true },
            new ContentNode { Id = _live, ContentTypeKey = "pages" });
        await _ctx.SaveChangesAsync();
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private Task<ContentGuardDecision> CheckAsync(ContentLifecycleAction action, Guid? node)
        => new RecycleBinLifecycleGuard(_ctx).CheckAsync(new ContentLifecycleRequest(action, "pages", node, null, ContentActor.System));

    [TestCase(ContentLifecycleAction.Save)]
    [TestCase(ContentLifecycleAction.Publish)]
    [TestCase(ContentLifecycleAction.Restore)]
    [TestCase(ContentLifecycleAction.CreateVariant)]
    public async Task CheckAsync_AChangeToABinnedItem_IsRefused_ForAnyone(ContentLifecycleAction action)
    {
        var decision = await CheckAsync(action, _binned);
        Assert.That((decision.Allowed, decision.Reason), Is.EqualTo((false, (string?)RecycleBinLifecycleGuard.InBinMessage)));
    }

    [TestCase(ContentLifecycleAction.Delete)]
    [TestCase(ContentLifecycleAction.RestoreDeleted)]
    [TestCase(ContentLifecycleAction.Purge)]
    public async Task CheckAsync_DeleteRestoreOrPurge_OfABinnedItem_Passes(ContentLifecycleAction action)
        => Assert.That((await CheckAsync(action, _binned)).Allowed, Is.True);

    [Test]
    public async Task CheckAsync_ALiveItemOrACreate_Passes()
    {
        Assert.Multiple(async () =>
        {
            Assert.That((await CheckAsync(ContentLifecycleAction.Save, _live)).Allowed, Is.True);
            Assert.That((await CheckAsync(ContentLifecycleAction.Save, null)).Allowed, Is.True);
        });
    }

    [Test]
    public void Guard_RejectsNulls()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new RecycleBinLifecycleGuard(null!), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinLifecycleGuard(_ctx).CheckAsync(null!), Throws.ArgumentNullException);
        });
    }
}
