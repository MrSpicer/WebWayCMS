using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Logging;

namespace WebWayCMS.Host.Tests.Logging;

[TestFixture]
public class LogEntryFlushServiceTests
{
    private LogEntryQueue _queue = null!;
    private ILogEntryStore _store = null!;
    private IServiceScopeFactory _scopes = null!;
    private StringWriter _errors = null!;
    private List<IReadOnlyList<CmsLogEntry>> _writes = null!;
    private List<bool> _guardDuringWrites = null!;

    [SetUp]
    public void SetUp()
    {
        _queue = new LogEntryQueue(Options.Create(new DatabaseLoggingOptions { QueueLimit = 2 }));
        _writes = [];
        _guardDuringWrites = [];
        _store = Substitute.For<ILogEntryStore>();
        _store.WriteAsync(Arg.Any<IReadOnlyList<CmsLogEntry>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _writes.Add(call.Arg<IReadOnlyList<CmsLogEntry>>());
                _guardDuringWrites.Add(LogWriteScope.IsActive);
                return Task.CompletedTask;
            });

        var services = new ServiceCollection();
        services.AddScoped(_ => _store);
        _scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        _errors = new StringWriter();
    }

    [TearDown]
    public void TearDown() => _errors.Dispose();

    private LogEntryFlushService Service(int batchSize = 100) =>
        new(_queue, _scopes, Options.Create(new DatabaseLoggingOptions { BatchSize = batchSize }), _errors);

    private void Enqueue(int count)
    {
        for (var i = 0; i < count; i++)
            _queue.TryEnqueue(TestLogEntries.At(LogLevel.Error, $"m{i}"));
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var options = Options.Create(new DatabaseLoggingOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new LogEntryFlushService(null!, _scopes, options), Throws.ArgumentNullException);
            Assert.That(() => new LogEntryFlushService(_queue, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new LogEntryFlushService(_queue, _scopes, null!), Throws.ArgumentNullException);
            Assert.That(() => new LogEntryFlushService(_queue, _scopes, options, null!), Throws.ArgumentNullException);
            Assert.That(() => new LogEntryFlushService(_queue, _scopes, options), Throws.Nothing);
        });
    }

    [Test]
    public async Task FlushAsync_Empty_WritesNothing()
    {
        await Service().FlushAsync(CancellationToken.None);
        Assert.That(_writes, Is.Empty);
    }

    [Test]
    public async Task FlushAsync_SplitsIntoBatches_InsideTheWriteGuard()
    {
        Enqueue(2);
        await Service(batchSize: 1).FlushAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_writes.Select(w => w.Single().Message), Is.EqualTo(new[] { "m0", "m1" }));
            Assert.That(_guardDuringWrites, Is.All.True);
            Assert.That(LogWriteScope.IsActive, Is.False);
            Assert.That(_errors.ToString(), Is.Empty);
        });
    }

    [Test]
    public async Task FlushAsync_FailedWrite_DropsTheBatch_ReportsOncePerStreak_ThenRecovery()
    {
        var service = Service();
        _store.WriteAsync(Arg.Any<IReadOnlyList<CmsLogEntry>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("db down"));

        Enqueue(1);
        await service.FlushAsync(CancellationToken.None);
        Enqueue(1);
        await service.FlushAsync(CancellationToken.None);

        var failures = _errors.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(failures, Does.Contain("InvalidOperationException: db down"));
            Assert.That(failures.Split("could not write").Length - 1, Is.EqualTo(1));
            Assert.That(_queue.Reader.Count, Is.Zero, "the failed batches were dropped");
        });

        _store.WriteAsync(Arg.Any<IReadOnlyList<CmsLogEntry>>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        Enqueue(1);
        await service.FlushAsync(CancellationToken.None);
        Enqueue(1);
        await service.FlushAsync(CancellationToken.None);

        Assert.That(_errors.ToString().Split("recovered").Length - 1, Is.EqualTo(1));
    }

    [Test]
    public async Task FlushAsync_ReportsDropsOnceEach()
    {
        var service = Service();
        Enqueue(5); // limit 2: three dropped

        await service.FlushAsync(CancellationToken.None);
        await service.FlushAsync(CancellationToken.None);

        var report = _errors.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(report, Does.Contain("3 log entries were dropped"));
            Assert.That(report.Split("dropped.").Length - 1, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Run_FlushesEachInterval_AndDrainsOnStop()
    {
        var service = new SteppedFlushService(_queue, _scopes, _errors);
        var firstWait = service.WaitForIdleAsync();
        await service.StartAsync(CancellationToken.None);
        await firstWait; // ExecuteAsync runs on its own thread: wait until the loop waits on its first tick

        Enqueue(1);
        var idle = service.WaitForIdleAsync();
        service.Tick();
        await idle;
        Assert.That(_writes, Has.Count.EqualTo(1));

        Enqueue(1);
        await service.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_writes, Has.Count.EqualTo(2), "stop drains the queue");
            Assert.That(_queue.TryEnqueue(TestLogEntries.At(LogLevel.Error)), Is.False, "the queue is closed");
        });
    }

    [Test]
    public async Task DelayAsync_Default_WaitsAndHonoursCancellation()
    {
        var service = new ExposedFlushService(_queue, _scopes, _errors);
        await service.Delay(TimeSpan.FromMilliseconds(1), CancellationToken.None);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        Assert.That(() => service.Delay(TimeSpan.FromMinutes(1), cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    private sealed class ExposedFlushService(LogEntryQueue queue, IServiceScopeFactory scopes, TextWriter errors)
        : LogEntryFlushService(queue, scopes, Options.Create(new DatabaseLoggingOptions()), errors)
    {
        public Task Delay(TimeSpan interval, CancellationToken ct) => DelayAsync(interval, ct);
    }

    /// <summary>Each delay completes when the test calls <see cref="Tick"/> (or the service stops).</summary>
    private sealed class SteppedFlushService(LogEntryQueue queue, IServiceScopeFactory scopes, TextWriter errors)
        : LogEntryFlushService(queue, scopes, Options.Create(new DatabaseLoggingOptions()), errors)
    {
        private TaskCompletionSource _tick = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Tick() => _tick.TrySetResult();

        /// <summary>Completes when the loop next starts waiting for a tick (read it before <see cref="Tick"/>).</summary>
        public Task WaitForIdleAsync() => _waiting.Task;

        protected override async Task DelayAsync(TimeSpan interval, CancellationToken ct)
        {
            _tick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var waiting = _waiting;
            _waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            waiting.TrySetResult();
            await _tick.Task.WaitAsync(ct);
        }
    }
}
