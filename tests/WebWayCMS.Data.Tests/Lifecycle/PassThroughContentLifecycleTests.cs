using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class PassThroughContentLifecycleTests
{
    private static readonly ContentOperation Operation = new(ContentLifecycleAction.Delete, "pages", Guid.NewGuid());

    [Test]
    public async Task EveryCall_AllowsAndRunsTheWork()
    {
        var lifecycle = PassThroughContentLifecycle.Instance;

        Assert.Multiple(async () =>
        {
            Assert.That((await lifecycle.AuthorizeAsync(Operation)).Allowed, Is.True);
            Assert.That(await lifecycle.RunAsync(Operation, _ => Task.FromResult("ran"), _ => "denied"), Is.EqualTo("ran"));
            Assert.That(await lifecycle.RunAsSystemAsync(Operation, _ => Task.FromResult("ran"), _ => "denied"), Is.EqualTo("ran"));
        });
    }
}
