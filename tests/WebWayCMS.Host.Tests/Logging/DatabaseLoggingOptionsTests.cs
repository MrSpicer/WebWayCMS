using Microsoft.Extensions.Logging;

using NUnit.Framework;

using WebWayCMS.Logging;

namespace WebWayCMS.Host.Tests.Logging;

[TestFixture]
public class DatabaseLoggingOptionsTests
{
    [Test]
    public void Defaults_AreValid_AndWarningAndAbove()
    {
        var options = new DatabaseLoggingOptions();
        Assert.Multiple(() =>
        {
            Assert.That(options.IsValid(), Is.True);
            Assert.That(options.Enabled, Is.True);
            Assert.That(options.MinimumLevel, Is.EqualTo(LogLevel.Warning));
            Assert.That(options.BatchSize, Is.EqualTo(100));
            Assert.That(options.FlushInterval, Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(options.QueueLimit, Is.EqualTo(10_000));
        });
    }

    [Test]
    public void IsValid_RejectsNoneAndUndefinedLevels()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new DatabaseLoggingOptions { MinimumLevel = LogLevel.None }.IsValid(), Is.False);
            Assert.That(new DatabaseLoggingOptions { MinimumLevel = (LogLevel)42 }.IsValid(), Is.False);
            Assert.That(new DatabaseLoggingOptions { MinimumLevel = LogLevel.Trace }.IsValid(), Is.True);
        });
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(DatabaseLoggingOptions.MaxBatchSize, true)]
    [TestCase(DatabaseLoggingOptions.MaxBatchSize + 1, false)]
    public void IsValid_BatchSizeBounds(int size, bool valid) =>
        Assert.That(new DatabaseLoggingOptions { BatchSize = size }.IsValid(), Is.EqualTo(valid));

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(DatabaseLoggingOptions.MaxQueueLimit, true)]
    [TestCase(DatabaseLoggingOptions.MaxQueueLimit + 1, false)]
    public void IsValid_QueueLimitBounds(int limit, bool valid) =>
        Assert.That(new DatabaseLoggingOptions { QueueLimit = limit }.IsValid(), Is.EqualTo(valid));

    [TestCase(99, false)]
    [TestCase(100, true)]
    [TestCase(60_000, true)]
    [TestCase(60_001, false)]
    public void IsValid_FlushIntervalBounds(int milliseconds, bool valid) =>
        Assert.That(new DatabaseLoggingOptions { FlushInterval = TimeSpan.FromMilliseconds(milliseconds) }.IsValid(),
            Is.EqualTo(valid));
}
