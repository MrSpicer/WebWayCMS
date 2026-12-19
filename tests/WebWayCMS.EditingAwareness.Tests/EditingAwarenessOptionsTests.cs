using NUnit.Framework;

using WebWayCMS.Data.Services.Editing;

namespace WebWayCMS.Data.Tests.Editing;

[TestFixture]
public class EditingAwarenessOptionsTests
{
    [Test]
    public void Defaults_AreValid()
    {
        var options = new EditingAwarenessOptions();
        Assert.Multiple(() =>
        {
            Assert.That(options.IsValid(), Is.True);
            Assert.That(options.Enabled, Is.True);
            Assert.That(options.HeartbeatSeconds, Is.EqualTo(15));
            Assert.That(options.PresenceExpiry, Is.EqualTo(TimeSpan.FromSeconds(45)));
            Assert.That(options.ActivityRetention, Is.EqualTo(TimeSpan.FromDays(7)));
            Assert.That(options.PruneInterval, Is.EqualTo(TimeSpan.FromMinutes(10)));
        });
    }

    private static IEnumerable<TestCaseData> InvalidCases()
    {
        yield return new TestCaseData(new EditingAwarenessOptions { HeartbeatSeconds = 4 }).SetName("Heartbeat below min");
        yield return new TestCaseData(new EditingAwarenessOptions { HeartbeatSeconds = 121, PresenceExpirySeconds = 300 }).SetName("Heartbeat above max");
        yield return new TestCaseData(new EditingAwarenessOptions { PresenceExpirySeconds = 15 }).SetName("Expiry not above heartbeat");
        yield return new TestCaseData(new EditingAwarenessOptions { PresenceExpirySeconds = 601 }).SetName("Expiry above max");
        yield return new TestCaseData(new EditingAwarenessOptions { ActivityRetention = TimeSpan.FromMinutes(59) }).SetName("Retention below min");
        yield return new TestCaseData(new EditingAwarenessOptions { ActivityRetention = TimeSpan.FromDays(91) }).SetName("Retention above max");
        yield return new TestCaseData(new EditingAwarenessOptions { PruneInterval = TimeSpan.FromSeconds(59) }).SetName("Prune below min");
        yield return new TestCaseData(new EditingAwarenessOptions { PruneInterval = TimeSpan.FromDays(2) }).SetName("Prune above max");
    }

    [TestCaseSource(nameof(InvalidCases))]
    public void IsValid_OutOfRange_False(EditingAwarenessOptions options) =>
        Assert.That(options.IsValid(), Is.False);
}
