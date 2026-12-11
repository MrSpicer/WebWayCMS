using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Logging;

namespace WebWayCMS.Host.Tests.Logging;

[TestFixture]
public class LogEntryQueueTests
{
    private static LogEntryQueue Queue(LogLevel minimum = LogLevel.Warning, int limit = 10) =>
        new(Options.Create(new DatabaseLoggingOptions { MinimumLevel = minimum, QueueLimit = limit }));

    [Test]
    public void Constructor_NullOptions_Throws() =>
        Assert.That(() => new LogEntryQueue(null!), Throws.ArgumentNullException);

    [Test]
    public void TryEnqueue_AtOrAboveMinimum_Queues()
    {
        var queue = Queue();
        Assert.Multiple(() =>
        {
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Warning)), Is.True);
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Critical)), Is.True);
            Assert.That(queue.Reader.Count, Is.EqualTo(2));
        });
    }

    [Test]
    public void TryEnqueue_BelowMinimumOrNone_Refused()
    {
        var queue = Queue();
        Assert.Multiple(() =>
        {
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Information)), Is.False);
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.None)), Is.False);
            Assert.That(queue.TryEnqueue(null!), Is.False);
            Assert.That(queue.Reader.Count, Is.Zero);
            Assert.That(queue.DroppedCount, Is.Zero);
        });
    }

    [Test]
    public void TryEnqueue_WhileTheStoreWrites_Refused()
    {
        var queue = Queue();
        using (LogWriteScope.Enter())
        {
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Error)), Is.False);
        }
        Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Error)), Is.True);
    }

    [Test]
    public void TryEnqueue_Full_DropsAndCounts()
    {
        var queue = Queue(limit: 1);
        Assert.Multiple(() =>
        {
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Error)), Is.True);
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Error)), Is.False);
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Error)), Is.False);
            Assert.That(queue.DroppedCount, Is.EqualTo(2));
        });
    }

    [Test]
    public void Complete_StopsAccepting_ButKeepsWhatIsQueued()
    {
        var queue = Queue();
        queue.TryEnqueue(TestLogEntries.At(LogLevel.Error, "kept"));
        queue.Complete();

        Assert.Multiple(() =>
        {
            Assert.That(queue.TryEnqueue(TestLogEntries.At(LogLevel.Error)), Is.False);
            Assert.That(queue.Reader.TryRead(out var entry), Is.True);
            Assert.That(entry!.Message, Is.EqualTo("kept"));
        });
    }
}
