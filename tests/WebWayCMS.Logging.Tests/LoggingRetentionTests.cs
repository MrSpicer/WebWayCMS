using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Logging.Retention;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class LoggingRetentionTests
{
    private static readonly DateTime T0 = new(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private string _db = null!;

    private static LogEntryDTO Row(long id, DateTime timestamp) => new()
    {
        Id = id,
        TimestampUtc = timestamp,
        Level = "Information",
        LevelValue = 2,
        Message = "entry",
    };

    [Test]
    public async Task EfStore_DeleteBeforeAsync_DeletesOlderRowsInBatches()
    {
        using var ctx = TestContexts.Logging(_db);
        ctx.Set<LogEntryDTO>().AddRange(
            Row(1, T0.AddDays(-5)), Row(2, T0.AddDays(-2)), Row(3, T0.AddMinutes(1)), Row(4, T0.AddDays(1)));
        await ctx.SaveChangesAsync();
        var store = new EfLogEntryStore(ctx);

        var removed = await store.DeleteBeforeAsync(T0);

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(2));
            Assert.That(ctx.Set<LogEntryDTO>().Select(r => r.Id).OrderBy(id => id).ToList(), Is.EqualTo(new long[] { 3, 4 }));
            Assert.That(ctx.ChangeTracker.HasChanges(), Is.False);
        });
    }

    [Test]
    public async Task EfStore_DeleteBeforeAsync_WithNothingOlder_ReturnsZero()
    {
        using var ctx = TestContexts.Logging(_db);
        ctx.Set<LogEntryDTO>().Add(Row(1, T0));
        await ctx.SaveChangesAsync();

        Assert.That(await new EfLogEntryStore(ctx).DeleteBeforeAsync(T0), Is.Zero);
    }

    [Test]
    public void Rule_Properties()
    {
        var rule = new LoggingRetentionRule();
        Assert.Multiple(() =>
        {
            Assert.That(rule.Key, Is.EqualTo("Logs"));
            Assert.That(rule.DefaultDays, Is.EqualTo(30));
            Assert.That(rule.PerSite, Is.False);
            Assert.That(rule.PerTenant, Is.True);
        });
    }

    [Test]
    public async Task Rule_RunAsync_DeletesThroughTheStore()
    {
        var store = Substitute.For<ILogEntryStore>();
        store.DeleteBeforeAsync(T0, Arg.Any<CancellationToken>()).Returns(4);
        var services = new ServiceCollection().AddSingleton(store).BuildServiceProvider();

        Assert.That(await new LoggingRetentionRule().RunAsync(services, T0), Is.EqualTo(4));
        await store.Received(1).DeleteBeforeAsync(T0, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Rule_NullServices_Throws()
    {
        Assert.That(async () => await new LoggingRetentionRule().RunAsync(null!, T0), Throws.ArgumentNullException);
    }
}
