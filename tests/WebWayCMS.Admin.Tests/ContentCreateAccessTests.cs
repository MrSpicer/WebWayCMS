using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentCreateAccessTests
{
    [Test]
    public async Task AllowsAsync_AsksTheGateForACreateOfTheType()
    {
        var lifecycle = Substitute.For<IContentLifecycle>();
        lifecycle.AuthorizeAsync(new ContentOperation(ContentLifecycleAction.Save, "faqs", null), Arg.Any<CancellationToken>())
            .Returns(ContentGuardDecision.Allow);
        lifecycle.AuthorizeAsync(new ContentOperation(ContentLifecycleAction.Save, "articles", null), Arg.Any<CancellationToken>())
            .Returns(ContentGuardDecision.Deny("No."));

        Assert.Multiple(async () =>
        {
            Assert.That(await ContentCreateAccess.AllowsAsync(lifecycle, "faqs"), Is.True);
            Assert.That(await ContentCreateAccess.AllowsAsync(lifecycle, "articles"), Is.False);
        });
    }

    [Test]
    public async Task AllowsAsync_InAParent_AsksForACreateThere()
    {
        var parent = Guid.NewGuid();
        var lifecycle = new Lifecycle.CapturingContentLifecycle();

        await ContentCreateAccess.AllowsAsync(lifecycle, "faqs", default, parent);

        Assert.That(lifecycle.Authorized, Is.EqualTo(new[] { new ContentOperation(ContentLifecycleAction.Save, "faqs", ParentNodeId: parent) }));
    }

    [Test]
    public async Task AllowsAsync_NoGateOrNoType_IsFalse()
    {
        var lifecycle = Substitute.For<IContentLifecycle>();
        lifecycle.AuthorizeAsync(Arg.Any<ContentOperation>(), Arg.Any<CancellationToken>()).Returns(ContentGuardDecision.Allow);

        Assert.Multiple(async () =>
        {
            Assert.That(await ContentCreateAccess.AllowsAsync(null, "faqs"), Is.False);
            Assert.That(await ContentCreateAccess.AllowsAsync(lifecycle, null), Is.False);
            Assert.That(await ContentCreateAccess.AllowsAsync(lifecycle, string.Empty), Is.False);
        });
    }
}
