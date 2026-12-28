using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class ContentLifecycleTests
{
    private static readonly ContentOperation SavePage = new(ContentLifecycleAction.Save, "pages", Guid.NewGuid());

    private static IContentLifecycleGuard Guard(ContentGuardDecision decision)
    {
        var guard = Substitute.For<IContentLifecycleGuard>();
        guard.CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>()).Returns(decision);
        return guard;
    }

    private static LifecycleHarness NewHarness(IEnumerable<IContentLifecycleGuard>? guards = null, params IContentLifecycleHandler[] handlers)
        => new(TestContexts.Cms(TestContexts.NewDb()), guards, handlers);

    private static LifecycleHarness NewInTransactionHarness(params IContentLifecycleGuard[] guards)
        => new(TestContexts.CmsInTransaction(TestContexts.NewDb()), guards);

    private static TransactionEndEventData Committed(DbContext ctx) => new(
        null!, (_, _) => "", Substitute.For<System.Data.Common.DbTransaction>(), ctx, Guid.NewGuid(), Guid.NewGuid(), false,
        DateTimeOffset.UtcNow, TimeSpan.Zero);

    [Test]
    public void Ctor_NullArguments_Throw()
    {
        using var ctx = TestContexts.Cms(TestContexts.NewDb());
        var provider = new ServiceCollection().BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var actors = new DefaultContentActorContext();

        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentLifecycle(null!, actors, provider, scopes), Throws.ArgumentNullException);
            Assert.That(() => new ContentLifecycle(ctx, null!, provider, scopes), Throws.ArgumentNullException);
            Assert.That(() => new ContentLifecycle(ctx, actors, null!, scopes), Throws.ArgumentNullException);
            Assert.That(() => new ContentLifecycle(ctx, actors, provider, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void For_ReturnsTheGateOfItsContextOnly()
    {
        var harness = NewHarness();
        using var other = TestContexts.Cms(TestContexts.NewDb());

        Assert.Multiple(() =>
        {
            Assert.That(ContentLifecycle.For(harness.Context), Is.SameAs(harness.Lifecycle));
            Assert.That(ContentLifecycle.For(other), Is.Null);
            Assert.That(ContentLifecycle.For(null), Is.Null);
        });
    }

    [Test]
    public async Task AuthorizeAsync_NoGuards_Allows()
    {
        var decision = await NewHarness().Lifecycle.AuthorizeAsync(SavePage);

        Assert.That(decision.Allowed, Is.True);
    }

    [Test]
    public async Task AuthorizeAsync_FirstDenyWins_AndLaterGuardsAreNotAsked()
    {
        var allow = Guard(ContentGuardDecision.Allow);
        var deny = Guard(ContentGuardDecision.Deny("no"));
        var never = Guard(ContentGuardDecision.Deny("later"));

        var decision = await NewHarness([allow, deny, never]).Lifecycle.AuthorizeAsync(SavePage);

        Assert.That(decision, Is.EqualTo(ContentGuardDecision.Deny("no")));
        await never.DidNotReceive().CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AuthorizeAsync_PassesTheOperationAndTheCurrentActor()
    {
        var guard = Guard(ContentGuardDecision.Allow);
        var operation = new ContentOperation(ContentLifecycleAction.Publish, "pages", Guid.NewGuid(), Guid.NewGuid());

        await NewHarness([guard]).Lifecycle.AuthorizeAsync(operation);

        await guard.Received(1).CheckAsync(
            ContentLifecycleRequest.For(operation, ContentActor.Anonymous), Arg.Any<CancellationToken>());
    }

    [Test]
    public void RunAsync_NullDelegates_Throw()
    {
        var lifecycle = NewHarness().Lifecycle;

        Assert.Multiple(() =>
        {
            Assert.That(() => lifecycle.RunAsync<int>(SavePage, null!, _ => 0), Throws.ArgumentNullException);
            Assert.That(() => lifecycle.RunAsync(SavePage, _ => Task.FromResult(1), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task RunAsync_Denied_ReturnsTheDenialWithTheReason_AndRunsNothing()
    {
        var ran = false;

        var result = await NewHarness([Guard(ContentGuardDecision.Deny("Not yours."))]).Lifecycle
            .RunAsync(SavePage, _ => { ran = true; return Task.FromResult("done"); }, reason => reason);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo("Not yours."));
            Assert.That(ran, Is.False);
        });
    }

    [Test]
    public async Task RunAsync_DeniedWithoutAReason_ReturnsTheActionsDeniedMessage()
    {
        var result = await NewHarness([Guard(new ContentGuardDecision(false, null))]).Lifecycle
            .RunAsync(SavePage, _ => Task.FromResult("done"), reason => reason);

        Assert.That(result, Is.EqualTo(ContentLifecycle.DeniedMessage(ContentLifecycleAction.Save)));
    }

    [Test]
    public async Task RunAsync_Allowed_DispatchesOneEventWithTheCommittedChanges()
    {
        var harness = NewHarness();
        var first = LifecycleHarness.Change();
        var second = LifecycleHarness.Change(kind: ContentChangeKind.Published);

        var result = await harness.Lifecycle.RunAsync(SavePage, async c =>
        {
            await harness.Lifecycle.RecordAsync(first, c);
            await harness.Lifecycle.RecordAsync(second, c);
            return 42;
        }, _ => 0);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(42));
            Assert.That(harness.Events, Has.Count.EqualTo(1));
            Assert.That(harness.Events[0].Changes, Is.EqualTo(new[] { first, second }));
            Assert.That(harness.Events[0].Request, Is.EqualTo(ContentLifecycleRequest.For(SavePage, ContentActor.Anonymous)));
            Assert.That(harness.Events[0].IsGated, Is.True);
        });
    }

    [Test]
    public async Task RunAsync_NothingWritten_DispatchesNothing()
    {
        var harness = NewHarness();

        await harness.Lifecycle.RunAsync(SavePage, _ => Task.FromResult(1), _ => 0);

        Assert.That(harness.Events, Is.Empty);
    }

    [TestCase(false, 2, TestName = "RunAsync_Nested_JoinsTheOuterRun_AndAUsersNestedWriteIsCheckedOnItsOwn")]
    [TestCase(true, 1, TestName = "RunAsync_Nested_JoinsTheOuterRun_WithoutAskingTheGuardsAgain_ForTheSystem")]
    public async Task RunAsync_Nested_JoinsTheOuterRun(bool asSystem, int checks)
    {
        var guard = Guard(ContentGuardDecision.Allow);
        var harness = NewHarness([guard]);
        var inner = LifecycleHarness.Change();

        Func<CancellationToken, Task<int>> work = async c =>
            await harness.Lifecycle.RunAsync(new ContentOperation(ContentLifecycleAction.Publish, "routes"), async c2 =>
            {
                await harness.Lifecycle.RecordAsync(inner, c2);
                return 1;
            }, _ => 0, c);
        if (asSystem)
            await harness.Lifecycle.RunAsSystemAsync(SavePage, work, _ => 0);
        else
            await harness.Lifecycle.RunAsync(SavePage, work, _ => 0);

        await guard.Received(checks).CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>());
        Assert.Multiple(() =>
        {
            Assert.That(harness.Events, Has.Count.EqualTo(1));
            Assert.That(harness.Events[0].Request.Action, Is.EqualTo(ContentLifecycleAction.Save));
            Assert.That(harness.Events[0].Changes, Is.EqualTo(new[] { inner }));
        });
    }

    [Test]
    public async Task RunAsync_AfterARunEnded_TheNextRunIsGatedAgain()
    {
        var guard = Guard(ContentGuardDecision.Allow);
        var lifecycle = NewHarness([guard]).Lifecycle;

        await lifecycle.RunAsync(SavePage, _ => Task.FromResult(1), _ => 0);
        await lifecycle.RunAsync(SavePage, _ => Task.FromResult(1), _ => 0);

        await guard.Received(2).CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunAsync_WorkThrows_StillDispatchesWhatItCommitted()
    {
        var harness = NewHarness();
        var change = LifecycleHarness.Change();

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await harness.Lifecycle.RunAsync<int>(SavePage, async c =>
        {
            await harness.Lifecycle.RecordAsync(change, c);
            throw new InvalidOperationException("boom");
        }, _ => 0));

        Assert.That(harness.Events.Single().Changes, Is.EqualTo(new[] { change }));
    }

    [Test]
    public async Task RunAsync_AFailingHandler_IsSkipped_AndTheOthersStillRun()
    {
        var failing = Substitute.For<IContentLifecycleHandler>();
        failing.HandleAsync(Arg.Any<ContentLifecycleEvent>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("handler broke")));
        var harness = NewHarness(null, failing);

        var result = await harness.Lifecycle.RunAsync(SavePage, async c =>
        {
            await harness.Lifecycle.RecordAsync(LifecycleHarness.Change(), c);
            return "saved";
        }, _ => "denied");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo("saved"));
            Assert.That(harness.Events, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task RunAsync_AHandlersOwnRun_IsGatedOnItsOwn()
    {
        var guard = Guard(ContentGuardDecision.Allow);
        var harness = NewHarness([guard]);
        var nested = new ReentrantHandler(harness);
        var withHandler = new LifecycleHarness(harness.Context, [guard], nested);

        await withHandler.Lifecycle.RunAsync(SavePage, async c =>
        {
            await withHandler.Lifecycle.RecordAsync(LifecycleHarness.Change(), c);
            return 1;
        }, _ => 0);

        // The outer run, then the handler's own run: each asked the guard.
        await guard.Received(2).CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunAsync_WhatAHandlerWrites_IsNotTheCallersSavedVersion()
    {
        var node = Guid.NewGuid();
        var handler = Substitute.For<IContentLifecycleHandler>();
        handler.HandleAsync(Arg.Any<ContentLifecycleEvent>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            SavedVersionScope.Report(node, default, 9);
            return Task.CompletedTask;
        });
        var lifecycle = new LifecycleHarness(NewHarness([]).Context, null, handler).Lifecycle;

        using var saved = SavedVersionScope.Begin();
        await lifecycle.RunAsync(SavePage, async c =>
        {
            SavedVersionScope.Report(node, default, 8);
            await lifecycle.RecordAsync(LifecycleHarness.Change(), c);
            return 1;
        }, _ => 0);

        await handler.ReceivedWithAnyArgs(1).HandleAsync(default!, default);
        Assert.That(saved.NumberOf(node, default), Is.EqualTo(8));
    }

    [Test]
    public async Task RunAsSystemAsync_TheGuardsSeeTheSystemActor_OnlyInsideTheRun()
    {
        var guard = Guard(ContentGuardDecision.Allow);
        var lifecycle = NewHarness([guard]).Lifecycle;

        await lifecycle.RunAsSystemAsync(SavePage, _ => Task.FromResult(1), _ => 0);
        await lifecycle.AuthorizeAsync(SavePage);

        Received.InOrder(() =>
        {
            guard.CheckAsync(Arg.Is<ContentLifecycleRequest>(r => r.Actor.IsSystem), Arg.Any<CancellationToken>());
            guard.CheckAsync(Arg.Is<ContentLifecycleRequest>(r => !r.Actor.IsSystem), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public void RecordAsync_Null_Throws()
        => Assert.That(() => NewHarness().Lifecycle.RecordAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task RecordAsync_InATransaction_WaitsForTheCommit()
    {
        var harness = NewInTransactionHarness();
        var change = LifecycleHarness.Change();

        await harness.Lifecycle.RunAsync(SavePage, async c =>
        {
            await harness.Lifecycle.RecordAsync(change, c);
            Assert.That(harness.Events, Is.Empty);
            await new ContentLifecycleTransactionInterceptor().TransactionCommittedAsync(null!, Committed(harness.Context), c);
            return 1;
        }, _ => 0);

        Assert.That(harness.Events.Single().Changes, Is.EqualTo(new[] { change }));
    }

    [Test]
    public async Task RecordAsync_InATransactionThatRollsBack_IsDropped()
    {
        var harness = NewInTransactionHarness();

        await harness.Lifecycle.RunAsync(SavePage, async c =>
        {
            await harness.Lifecycle.RecordAsync(LifecycleHarness.Change(), c);
            harness.Lifecycle.OnTransactionEnded();
            await harness.Lifecycle.OnTransactionCommittedAsync();
            return 1;
        }, _ => 0);

        Assert.That(harness.Events, Is.Empty);
    }

    [Test]
    public async Task RecordAsync_CommittedAfterItsRunReturned_IsReportedOnItsOwn_UnderTheRunsRequest()
    {
        var harness = NewInTransactionHarness();
        var change = LifecycleHarness.Change();

        await harness.Lifecycle.RunAsync(SavePage, async c =>
        {
            await harness.Lifecycle.RecordAsync(change, c);
            await harness.Lifecycle.RecordAsync(LifecycleHarness.Change(), c);
            return 1;
        }, _ => 0);
        Assert.That(harness.Events, Is.Empty);

        await harness.Lifecycle.OnTransactionCommittedAsync();

        Assert.Multiple(() =>
        {
            Assert.That(harness.Events, Has.Count.EqualTo(1));
            Assert.That(harness.Events[0].Changes, Has.Count.EqualTo(2).And.Contains(change));
            Assert.That(harness.Events[0].Request.Action, Is.EqualTo(ContentLifecycleAction.Save));
            Assert.That(harness.Events[0].IsGated, Is.True);
        });
    }

    [TestCase(ContentChangeKind.Created, ContentLifecycleAction.Save)]
    [TestCase(ContentChangeKind.Edited, ContentLifecycleAction.Save)]
    [TestCase(ContentChangeKind.Published, ContentLifecycleAction.Publish)]
    [TestCase(ContentChangeKind.Unpublished, ContentLifecycleAction.Unpublish)]
    [TestCase(ContentChangeKind.PublishReverted, ContentLifecycleAction.Unpublish)]
    [TestCase(ContentChangeKind.Restored, ContentLifecycleAction.Restore)]
    [TestCase(ContentChangeKind.Deleted, ContentLifecycleAction.Delete)]
    [TestCase(ContentChangeKind.VersionDeleted, ContentLifecycleAction.DeleteVersion)]
    [TestCase(ContentChangeKind.Submitted, ContentLifecycleAction.Submit)]
    [TestCase(ContentChangeKind.Approved, ContentLifecycleAction.Approve)]
    [TestCase(ContentChangeKind.Rejected, ContentLifecycleAction.Reject)]
    [TestCase(ContentChangeKind.RestoredFromBin, ContentLifecycleAction.RestoreDeleted)]
    [TestCase(ContentChangeKind.Purged, ContentLifecycleAction.Purge)]
    [TestCase(ContentChangeKind.Redacted, ContentLifecycleAction.Redact)]
    public async Task RecordAsync_OutsideAnyRun_IsDispatchedUngated_AsTheMatchingAction(
        ContentChangeKind kind, ContentLifecycleAction action)
    {
        var harness = NewHarness();
        var type = $"ungated-{Guid.NewGuid():N}";
        var change = LifecycleHarness.Change(type, kind);

        await harness.Lifecycle.RecordAsync(change);
        await harness.Lifecycle.RecordAsync(LifecycleHarness.Change(type, kind)); // warned once already

        Assert.Multiple(() =>
        {
            Assert.That(harness.Events, Has.Count.EqualTo(2));
            Assert.That(harness.Events[0].IsGated, Is.False);
            Assert.That(harness.Events[0].Changes, Is.EqualTo(new[] { change }));
            Assert.That(harness.Events[0].Request, Is.EqualTo(
                new ContentLifecycleRequest(action, type, change.NodeId, null, ContentActor.Anonymous)));
        });
    }

    [Test]
    public async Task OnTransactionCommittedAsync_NothingPending_DispatchesNothing()
    {
        var harness = NewInTransactionHarness();

        await harness.Lifecycle.OnTransactionCommittedAsync();

        Assert.That(harness.Events, Is.Empty);
    }

    [TestCase(ContentLifecycleAction.Save, "save")]
    [TestCase(ContentLifecycleAction.Publish, "publish")]
    [TestCase(ContentLifecycleAction.Unpublish, "unpublish")]
    [TestCase(ContentLifecycleAction.Restore, "restore")]
    [TestCase(ContentLifecycleAction.Delete, "delete")]
    [TestCase(ContentLifecycleAction.DeleteVersion, "delete versions of")]
    [TestCase(ContentLifecycleAction.Move, "move")]
    [TestCase(ContentLifecycleAction.Reorder, "reorder")]
    [TestCase(ContentLifecycleAction.Revert, "revert")]
    [TestCase(ContentLifecycleAction.Discard, "discard changes to")]
    [TestCase(ContentLifecycleAction.CreateVariant, "create a variant of")]
    [TestCase(ContentLifecycleAction.DeleteVariant, "delete a variant of")]
    [TestCase(ContentLifecycleAction.Submit, "submit")]
    [TestCase(ContentLifecycleAction.Approve, "approve")]
    [TestCase(ContentLifecycleAction.Reject, "reject")]
    [TestCase(ContentLifecycleAction.RestoreDeleted, "restore")]
    [TestCase(ContentLifecycleAction.Purge, "permanently delete")]
    [TestCase(ContentLifecycleAction.Redact, "redact")]
    public void DeniedMessage_NamesTheAction(ContentLifecycleAction action, string verb)
        => Assert.That(ContentLifecycle.DeniedMessage(action), Is.EqualTo($"You are not allowed to {verb} this content."));

    /// <summary>A handler that runs an action of its own through the gate it was raised by.</summary>
    private sealed class ReentrantHandler(LifecycleHarness harness) : IContentLifecycleHandler
    {
        public async Task HandleAsync(ContentLifecycleEvent lifecycleEvent, CancellationToken ct = default)
            => await harness.Lifecycle.RunAsync(SavePage, _ => Task.FromResult(1), _ => 0, ct);
    }
}
