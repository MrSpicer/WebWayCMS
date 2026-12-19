using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;

namespace WebWayCMS.Data.Tests.Hooks;

[TestFixture]
public class ContentStoreHooksTests
{
    private static IContentPublishRule Rule(ContentPublishRefusal? answer)
    {
        var rule = Substitute.For<IContentPublishRule>();
        rule.CheckAsync(Arg.Any<ContentVersion>(), Arg.Any<CancellationToken>()).Returns(answer);
        return rule;
    }

    private static IContentVersionDeletionHook Hook(string? refusal)
    {
        var hook = Substitute.For<IContentVersionDeletionHook>();
        hook.RefuseAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(refusal);
        return hook;
    }

    [Test]
    public void Constructor_NullArgs_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentStoreHooks(null!, []), Throws.ArgumentNullException);
            Assert.That(() => new ContentStoreHooks([], null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task CheckPublishAsync_FirstRefusalWins_AndLaterRulesAreNotAsked()
    {
        var refusal = new ContentPublishRefusal("no");
        var last = Rule(new ContentPublishRefusal("later"));

        var answer = await new ContentStoreHooks([Rule(null), Rule(refusal), last], []).CheckPublishAsync(new ContentVersion());

        Assert.That(answer, Is.SameAs(refusal));
        await last.DidNotReceiveWithAnyArgs().CheckAsync(default!, default);
    }

    [Test]
    public async Task RefuseVersionDeleteAsync_FirstReasonWins()
        => Assert.That(await new ContentStoreHooks([], [Hook(null), Hook("in use"), Hook("later")]).RefuseVersionDeleteAsync(Guid.NewGuid()),
            Is.EqualTo("in use"));

    [Test]
    public async Task VersionsDeletingAsync_TellsEveryHook()
    {
        var hooks = new[] { Hook(null), Hook("in use") };
        Guid[] ids = [Guid.NewGuid()];

        await new ContentStoreHooks([], hooks).VersionsDeletingAsync(ids);

        foreach (var hook in hooks)
            await hook.Received(1).DeletingAsync(ids, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task None_LetsEverythingThrough()
    {
        Assert.That(await ContentStoreHooks.None.CheckPublishAsync(new ContentVersion()), Is.Null);
        Assert.That(await ContentStoreHooks.None.RefuseVersionDeleteAsync(Guid.NewGuid()), Is.Null);
    }
}
