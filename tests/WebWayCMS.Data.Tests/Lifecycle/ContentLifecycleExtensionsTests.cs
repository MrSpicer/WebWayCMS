using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class ContentLifecycleExtensionsTests
{
    private static readonly ContentOperation PublishPage = new(ContentLifecycleAction.Publish, "pages", Guid.NewGuid());
    private static readonly ContentOperation PublishItem = new(ContentLifecycleAction.Publish, "contentzoneitems", Guid.NewGuid());

    [Test]
    public void CheckItemAsync_NullLifecycle_Throws()
        => Assert.That(() => ((IContentLifecycle)null!).CheckItemAsync(PublishItem), Throws.ArgumentNullException);

    [Test]
    public async Task CheckItemAsync_IsNullWhenAllowed_AndTheReasonWhenRefused()
    {
        var lifecycle = new CapturingContentLifecycle();
        var allowed = await lifecycle.CheckItemAsync(PublishItem);
        lifecycle.DenyReason = "No.";

        Assert.Multiple(async () =>
        {
            Assert.That(allowed, Is.Null);
            Assert.That(await lifecycle.CheckItemAsync(PublishItem), Is.EqualTo("No."));
        });
    }

    [Test]
    public async Task CheckItemAsync_InARunningAction_ARefusalRefusesTheWholeAction()
    {
        var guard = Substitute.For<IContentLifecycleGuard>();
        guard.CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ContentLifecycleRequest>().NodeId == PublishItem.NodeId
                ? ContentGuardDecision.Deny("Not that item.")
                : ContentGuardDecision.Allow);
        var harness = new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()), [guard]);
        var ranAfter = false;

        var result = await harness.Lifecycle.RunAsync(PublishPage, async c =>
        {
            await harness.Lifecycle.CheckItemAsync(PublishItem, c);
            ranAfter = true;
            return "published";
        }, reason => reason);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo("Not that item."));
            Assert.That(ranAfter, Is.False);
        });
    }
}
