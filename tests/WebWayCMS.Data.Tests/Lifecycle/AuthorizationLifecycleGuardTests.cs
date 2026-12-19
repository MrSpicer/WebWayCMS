using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class AuthorizationLifecycleGuardTests
{
    private static ContentLifecycleRequest Request(ContentActor actor)
        => new(ContentLifecycleAction.Save, "pages", Guid.NewGuid(), null, actor);

    private static IContentAuthorizationGuard Guard(ContentGuardDecision decision)
    {
        var guard = Substitute.For<IContentAuthorizationGuard>();
        guard.CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>()).Returns(decision);
        return guard;
    }

    [Test]
    public void Ctor_NullGuards_Throws()
        => Assert.That(() => new AuthorizationLifecycleGuard(null!), Throws.ArgumentNullException);

    [Test]
    public void CheckAsync_NullRequest_Throws()
        => Assert.That(() => new AuthorizationLifecycleGuard([]).CheckAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task CheckAsync_NoGuardRegistered_OnlyTheSystemMayWrite()
    {
        var guard = new AuthorizationLifecycleGuard([]);

        var system = await guard.CheckAsync(Request(ContentActor.System));
        var anonymous = await guard.CheckAsync(Request(ContentActor.Anonymous));

        Assert.Multiple(() =>
        {
            Assert.That(system, Is.EqualTo(ContentGuardDecision.Allow));
            Assert.That(anonymous, Is.EqualTo(ContentGuardDecision.Deny(ContentLifecycle.DeniedMessage(ContentLifecycleAction.Save))));
        });
    }

    [Test]
    public async Task CheckAsync_EveryGuardAllows_IsAllowed()
    {
        var guard = new AuthorizationLifecycleGuard([Guard(ContentGuardDecision.Allow), Guard(ContentGuardDecision.Allow)]);

        Assert.That(await guard.CheckAsync(Request(ContentActor.Anonymous)), Is.EqualTo(ContentGuardDecision.Allow));
    }

    [Test]
    public async Task CheckAsync_AGuardRefuses_TheFirstRefusalWins()
    {
        var last = Guard(ContentGuardDecision.Deny("second"));
        var guard = new AuthorizationLifecycleGuard([Guard(ContentGuardDecision.Deny("first")), last]);

        Assert.That(await guard.CheckAsync(Request(ContentActor.System)), Is.EqualTo(ContentGuardDecision.Deny("first")));
        await last.DidNotReceive().CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>());
    }
}
