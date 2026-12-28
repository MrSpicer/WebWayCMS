using Microsoft.Extensions.Configuration;

using NUnit.Framework;

using WebWayCMS.Data.Services.Retention;
using WebWayCMS.Retention;

namespace WebWayCMS.Kernel.Tests.Retention;

/// <summary>The <c>DataRetention</c> section: read, then checked at startup.</summary>
[TestFixture]
public class DataRetentionOptionsTests
{
    private static DataRetentionOptions Read(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var options = new DataRetentionOptions();
        new DataRetentionOptionsSetup(configuration).Configure(options);
        return options;
    }

    [Test]
    public void Setup_ReadsTheIntervalAndEachRulesDays()
    {
        var options = Read(new()
        {
            ["DataRetention:Interval"] = "01:30:00",
            ["DataRetention:RecycleBin"] = "0",
            ["DataRetention:Logs"] = "7",
        });

        Assert.Multiple(() =>
        {
            Assert.That(options.Interval, Is.EqualTo(TimeSpan.FromMinutes(90)));
            Assert.That(options.Days, Is.EquivalentTo(new Dictionary<string, int> { ["RecycleBin"] = 0, ["Logs"] = 7 }));
            Assert.That(options.Invalid, Is.Empty);
            Assert.That(new DataRetentionOptionsValidator().Validate(null, options).Succeeded, Is.True);
        });
    }

    [Test]
    public void Validator_RefusesABadIntervalOrDays()
    {
        var options = Read(new()
        {
            ["DataRetention:Interval"] = "soon",
            ["DataRetention:RecycleBin"] = "thirty",
            ["DataRetention:Logs"] = "-1",
        });
        var zero = new DataRetentionOptions { Interval = TimeSpan.Zero };

        var result = new DataRetentionOptionsValidator().Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(options.Invalid, Is.EqualTo(new[] { "Interval", "RecycleBin" }));
            Assert.That(result.Failed, Is.True);
            Assert.That(result.Failures, Has.Exactly(1).Contains("DataRetention:Interval"));
            Assert.That(result.Failures, Has.Exactly(1).Contains("DataRetention:RecycleBin"));
            Assert.That(result.Failures, Has.Exactly(1).Contains("DataRetention:Logs"));
            Assert.That(new DataRetentionOptionsValidator().Validate(null, zero).Failed, Is.True);
        });
    }

    [Test]
    public void DaysFor_IsTheHostsValue_ElseTheRulesDefault()
    {
        var options = new DataRetentionOptions();
        options.Days["recyclebin"] = 5;
        var bin = new Rule("RecycleBin");
        Assert.Multiple(() =>
        {
            Assert.That(options.DaysFor(bin), Is.EqualTo(5));
            Assert.That(options.DaysFor(new Rule("Logs")), Is.EqualTo(30));
            Assert.That(() => options.DaysFor(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new DataRetentionOptionsSetup(null!), Throws.ArgumentNullException);
            Assert.That(() => new DataRetentionOptionsSetup(new ConfigurationBuilder().Build()).Configure(null!), Throws.ArgumentNullException);
            Assert.That(() => new DataRetentionOptionsValidator().Validate(null, null!), Throws.ArgumentNullException);
        });
    }

    private sealed class Rule(string key) : IDataRetentionRule
    {
        public string Key => key;

        public int DefaultDays => 30;

        public bool PerSite => false;

        public Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default) => Task.FromResult(0);
    }

    [TestCase(null, null, true)]
    [TestCase("true", true, true)]
    [TestCase("False", false, true)]
    [TestCase("maybe", null, false)]
    public void Enabled_IsReadAndChecked(string? value, bool? expected, bool valid)
    {
        var options = Read(value == null ? [] : new() { ["DataRetention:Enabled"] = value });
        var result = new DataRetentionOptionsValidator().Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(options.Enabled, Is.EqualTo(expected));
            Assert.That(options.Days, Is.Empty);
            Assert.That(result.Succeeded, Is.EqualTo(valid));
            Assert.That(result.Failures ?? [], valid ? Is.Empty : Has.One.Contains("DataRetention:Enabled must be true or false"));
        });
    }

    [Test]
    public void PerTenant_IsOffUnlessARuleSaysSo() => Assert.That(((IDataRetentionRule)new Rule("Logs")).PerTenant, Is.False);
}
