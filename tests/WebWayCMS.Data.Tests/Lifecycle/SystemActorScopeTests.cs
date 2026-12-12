using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class SystemActorScopeTests
{
    [Test]
    public void Begin_IsActiveUntilDisposed_AndNestedScopesRestoreTheOuterState()
    {
        Assert.That(SystemActorScope.IsActive, Is.False);

        using (SystemActorScope.Begin())
        {
            using (SystemActorScope.Begin())
                Assert.That(SystemActorScope.IsActive, Is.True);

            Assert.That(SystemActorScope.IsActive, Is.True);
        }

        Assert.That(SystemActorScope.IsActive, Is.False);
    }
}
