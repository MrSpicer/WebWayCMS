using NUnit.Framework;

using WebWayCMS.Data.Services.Retention;

namespace WebWayCMS.Data.Tests.Retention;

[TestFixture]
public class DataRetentionOptionsTests
{
    [Test]
    public void DaysFor_IsTheHostsValue_ElseTheRulesDefault()
    {
        var options = new DataRetentionOptions();
        options.Days["recyclebin"] = 5;
        Assert.Multiple(() =>
        {
            Assert.That(options.Interval, Is.EqualTo(TimeSpan.FromHours(6)));
            Assert.That(options.Invalid, Is.Empty);
            Assert.That(options.DaysFor(new Rule("RecycleBin")), Is.EqualTo(5));
            Assert.That(options.DaysFor(new Rule("Logs")), Is.EqualTo(30));
            Assert.That(options.Enabled, Is.Null);
            Assert.That(new DataRetentionOptions { Enabled = true }.Enabled, Is.True);
            Assert.That(((IDataRetentionRule)new Rule("Logs")).PerTenant, Is.False);
            Assert.That(() => options.DaysFor(null!), Throws.ArgumentNullException);
        });
    }

    private sealed class Rule(string key) : IDataRetentionRule
    {
        public string Key => key;

        public int DefaultDays => 30;

        public bool PerSite => false;

        public Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default) => Task.FromResult(0);
    }
}
