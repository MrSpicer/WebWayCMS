using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class LogWriteScopeTests
{
    [Test]
    public void Enter_MarksTheFlowUntilDisposed()
    {
        Assert.That(LogWriteScope.IsActive, Is.False);
        using (LogWriteScope.Enter())
        {
            Assert.That(LogWriteScope.IsActive, Is.True);
        }
        Assert.That(LogWriteScope.IsActive, Is.False);
    }

    [Test]
    public void Enter_Nested_RestoresTheOuterState()
    {
        using (LogWriteScope.Enter())
        {
            using (LogWriteScope.Enter())
            {
                Assert.That(LogWriteScope.IsActive, Is.True);
            }
            Assert.That(LogWriteScope.IsActive, Is.True);
        }
        Assert.That(LogWriteScope.IsActive, Is.False);
    }

    [Test]
    public async Task Enter_DoesNotReachAFlowThatDoesNotInheritIt()
    {
        using var scope = LogWriteScope.Enter();
        Task<bool> other;
        using (ExecutionContext.SuppressFlow())
        {
            other = Task.Run(() => LogWriteScope.IsActive);
        }
        Assert.That(await other, Is.False);
    }
}
