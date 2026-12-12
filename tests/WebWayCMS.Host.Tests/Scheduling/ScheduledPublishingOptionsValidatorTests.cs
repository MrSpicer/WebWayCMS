using NUnit.Framework;

using WebWayCMS.Scheduling;

namespace WebWayCMS.Host.Tests.Scheduling;

[TestFixture]
public class ScheduledPublishingOptionsValidatorTests
{
    private static bool Valid(TimeSpan interval)
        => new ScheduledPublishingOptionsValidator().Validate(null, new ScheduledPublishingOptions { PollInterval = interval }).Succeeded;

    [Test]
    public void Defaults_AreEnabled_EveryMinute_AndValid()
    {
        var options = new ScheduledPublishingOptions();
        Assert.Multiple(() =>
        {
            Assert.That(options.Enabled, Is.True);
            Assert.That(options.PollInterval, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(Valid(options.PollInterval), Is.True);
        });
    }

    [Test]
    public void Validate_PollIntervalBounds()
        => Assert.Multiple(() =>
        {
            Assert.That(Valid(TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(Valid(TimeSpan.FromHours(1)), Is.True);
            Assert.That(Valid(TimeSpan.FromSeconds(4)), Is.False);
            Assert.That(Valid(TimeSpan.Zero), Is.False);
            Assert.That(Valid(TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1))), Is.False);
        });
}
