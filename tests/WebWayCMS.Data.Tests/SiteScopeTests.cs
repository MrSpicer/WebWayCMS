using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteScopeTests
{
    private static readonly Guid SiteA = Guid.NewGuid();
    private static readonly Guid SiteB = Guid.NewGuid();

    [Test]
    public void Use_Nests_AndIsSeenByEveryInstance()
    {
        var scope = new SiteScope();
        Assert.That((scope.IsOpen, scope.SiteId), Is.EqualTo((false, (Guid?)null)));

        using (scope.Use(SiteA))
        {
            Assert.That((scope.IsOpen, new SiteScope().SiteId), Is.EqualTo((true, (Guid?)SiteA)));
            using (scope.Use(SiteB))
                Assert.That(scope.SiteId, Is.EqualTo(SiteB));
            using (scope.UseNoSite())
                Assert.That((scope.IsOpen, scope.SiteId), Is.EqualTo((true, (Guid?)null)));
            Assert.That(scope.SiteId, Is.EqualTo(SiteA));
        }

        Assert.That(scope.IsOpen, Is.False);
    }

    [Test]
    public async Task Use_FollowsTheAsyncFlow_WithoutLeakingToTheCaller()
    {
        var scope = new SiteScope();
        async Task<Guid?> OpenAsync(Guid site)
        {
            using var _ = scope.Use(site);
            await Task.Yield();
            return scope.SiteId;
        }

        var seen = await Task.WhenAll(OpenAsync(SiteA), OpenAsync(SiteB));

        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.EqualTo(new Guid?[] { SiteA, SiteB }));
            Assert.That(scope.IsOpen, Is.False);
        });
    }

    [Test]
    public void Use_EmptyId_Throws()
        => Assert.That(() => new SiteScope().Use(Guid.Empty), Throws.ArgumentException);
}
