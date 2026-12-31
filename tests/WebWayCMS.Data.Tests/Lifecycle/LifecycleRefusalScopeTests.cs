using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>What the gate tells the open <see cref="LifecycleRefusalScope"/>.</summary>
[TestFixture]
public class LifecycleRefusalScopeTests
{
    private static readonly ContentOperation Save = new(ContentLifecycleAction.Save, "pages", Guid.NewGuid());

    private static LifecycleHarness Harness(ContentGuardDecision decision)
    {
        var guard = Substitute.For<IContentLifecycleGuard>();
        guard.CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>()).Returns(decision);
        return new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()), [guard]);
    }

    private static Task<bool> RunAsync(LifecycleHarness harness) => harness.Lifecycle.RunAsync(Save, _ => Task.FromResult(true), _ => false);

    [Test]
    public async Task ARefusal_IsReported_WithItsReason()
    {
        using var refusal = LifecycleRefusalScope.Begin();
        var before = refusal.Reason;

        var saved = await RunAsync(Harness(ContentGuardDecision.Deny("Not yours.")));

        Assert.That((before, saved, refusal.Reason), Is.EqualTo(((string?)null, false, (string?)"Not yours.")));
    }

    [Test]
    public async Task AnAllowedAction_ReportsNothing()
    {
        using var refusal = LifecycleRefusalScope.Begin();

        Assert.That((await RunAsync(Harness(ContentGuardDecision.Allow)), refusal.Reason), Is.EqualTo((true, (string?)null)));
    }

    [Test]
    public void AnInnerScope_KeepsItsRefusals_AndOutsideAScopeNothingHappens()
    {
        using (var outer = LifecycleRefusalScope.Begin())
        {
            using (var inner = LifecycleRefusalScope.Begin())
            {
                LifecycleRefusalScope.Report("inner");
                Assert.That(inner.Reason, Is.EqualTo("inner"));
            }
            Assert.That(outer.Reason, Is.Null);
        }
        Assert.That(() => LifecycleRefusalScope.Report("nobody"), Throws.Nothing);
    }

    [Test]
    public async Task ARefusalToALifecycleHandler_IsNotTheCallers()
    {
        var handler = Substitute.For<IContentLifecycleHandler>();
        handler.WhenForAnyArgs(h => h.HandleAsync(default!, default)).Do(_ => LifecycleRefusalScope.Report("the handler's"));
        var harness = new LifecycleHarness(TestContexts.Cms(TestContexts.NewDb()), null, handler);
        using var refusal = LifecycleRefusalScope.Begin();

        await harness.Lifecycle.RunAsync(Save, async c =>
        {
            await harness.Lifecycle.RecordAsync(LifecycleHarness.Change(), c);
            return true;
        }, _ => false);

        Assert.That((handler.ReceivedCalls().Count(), refusal.Reason), Is.EqualTo((1, (string?)null)));
    }
}
