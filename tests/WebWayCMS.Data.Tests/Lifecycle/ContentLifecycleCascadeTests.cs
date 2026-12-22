using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>Each item of a user's cascade is checked on its own; one refusal refuses and rolls back the whole action.</summary>
[TestFixture]
public class ContentLifecycleCascadeTests
{
    private static readonly Guid Page = Guid.NewGuid();
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly ContentOperation PublishPage = new(ContentLifecycleAction.Publish, "pages", Page);
    private static readonly ContentOperation PublishItem = new(ContentLifecycleAction.Publish, "contentzoneitems", Item, Page);

    /// <summary>A guard that refuses the zone item only.</summary>
    private static IContentLifecycleGuard RefuseItem(string? reason = "Not that item.")
    {
        var guard = Substitute.For<IContentLifecycleGuard>();
        guard.CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<ContentLifecycleRequest>().NodeId == Item
                ? ContentGuardDecision.Deny(reason)
                : ContentGuardDecision.Allow);
        return guard;
    }

    private static ContentNode Tracked(LifecycleHarness harness)
    {
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages" };
        harness.Context.Add(node);
        return node;
    }

    [Test]
    public async Task ARefusedNestedItem_RefusesTheAction_AndDropsWhatItTracked()
    {
        var guard = RefuseItem();
        var harness = new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()), [guard]);
        var ranAfter = false;

        var result = await harness.Lifecycle.RunAsync(PublishPage, async c =>
        {
            Tracked(harness);
            await harness.Lifecycle.RunAsync(PublishItem, _ => Task.FromResult("item"), reason => reason, c);
            ranAfter = true;
            return "published";
        }, reason => $"denied: {reason}");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo("denied: Not that item."));
            Assert.That(ranAfter, Is.False);
            Assert.That(harness.Context.ChangeTracker.Entries(), Is.Empty);
        });
        await guard.Received(1).CheckAsync(Arg.Is<ContentLifecycleRequest>(r => r.NodeId == Item && r.RootNodeId == Page), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ARefusalTheWorkSwallows_StillRefusesTheAction()
    {
        var harness = new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()), [RefuseItem(null)]);

        var result = await harness.Lifecycle.RunAsync(PublishPage, async c =>
        {
            Tracked(harness);
            try
            {
                await harness.Lifecycle.RunAsync(PublishItem, _ => Task.FromResult("item"), reason => reason, c);
            }
            catch (ContentLifecycleDeniedException)
            {
                // A handler that turns every exception into an error result.
            }
            return "published";
        }, reason => reason);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(ContentLifecycle.DeniedMessage(ContentLifecycleAction.Publish)));
            Assert.That(harness.Context.ChangeTracker.Entries(), Is.Empty);
        });
    }

    [Test]
    public async Task InACallersTransaction_TheRefusalIsReturned_ForTheCallerToRollBack()
    {
        var harness = new LifecycleHarness(TestContexts.CmsInTransaction(TestContexts.NewDb()), [RefuseItem()]);

        var swallowed = await harness.Lifecycle.RunAsync(PublishPage, async c =>
        {
            try
            {
                await harness.Lifecycle.RunAsync(PublishItem, _ => Task.FromResult(1), _ => 0, c);
            }
            catch (ContentLifecycleDeniedException)
            {
            }
            return "published";
        }, reason => reason);
        var thrown = await harness.Lifecycle.RunAsync(PublishPage, async c =>
            await harness.Lifecycle.RunAsync(PublishItem, _ => Task.FromResult("item"), r => r, c), reason => $"denied: {reason}");

        Assert.Multiple(() =>
        {
            Assert.That(swallowed, Is.EqualTo("Not that item."));
            Assert.That(thrown, Is.EqualTo("denied: Not that item."));
        });
    }

    [Test]
    public async Task TheActionsOwnItemAndTheSystemsWrites_AreNotAskedAgain()
    {
        var guard = Substitute.For<IContentLifecycleGuard>();
        guard.CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>()).Returns(ContentGuardDecision.Allow);
        var harness = new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()), [guard]);

        var result = await harness.Lifecycle.RunAsync(PublishPage, async c =>
        {
            await harness.Lifecycle.RunAsync(PublishPage, _ => Task.FromResult(1), _ => 0, c);
            await harness.Lifecycle.RunAsSystemAsync(PublishItem, _ => Task.FromResult(1), _ => 0, c);
            await harness.Lifecycle.RunAsync(PublishPage with { Action = ContentLifecycleAction.Save }, _ => Task.FromResult(1), _ => 0, c);
            await harness.Lifecycle.RunAsync(PublishPage with { ContentTypeKey = "pagelayouts" }, _ => Task.FromResult(1), _ => 0, c);
            return "published";
        }, reason => reason);

        Assert.That(result, Is.EqualTo("published"));
        await guard.Received(3).CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>());
        await guard.DidNotReceive().CheckAsync(Arg.Is<ContentLifecycleRequest>(r => r.NodeId == Item), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task WorkThatThrows_RollsBack_AndThrows()
    {
        var harness = new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()));

        Assert.That(async () => await harness.Lifecycle.RunAsync<int>(PublishPage, _ =>
        {
            Tracked(harness);
            throw new InvalidOperationException("boom");
        }, _ => 0), Throws.InvalidOperationException.With.Message.EqualTo("boom"));
        Assert.That(harness.Context.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task TheSystemsAction_RunsWithoutAGateTransaction_AndKeepsWhatItTracked()
    {
        var harness = new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()));

        var result = await harness.Lifecycle.RunAsSystemAsync(PublishPage, _ =>
        {
            Tracked(harness);
            return Task.FromResult("done");
        }, reason => reason);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo("done"));
            Assert.That(harness.Context.ChangeTracker.Entries().Count(), Is.EqualTo(1));
        });
    }
}
