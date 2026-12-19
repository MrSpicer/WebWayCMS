using Microsoft.Extensions.Logging;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class EfLogEntryStoreTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private string _db = null!;
    private LoggingDbContext _ctx = null!;
    private EfLogEntryStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _ctx = TestContexts.Logging(_db);
        _store = new EfLogEntryStore(_ctx);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static CmsLogEntry Entry(
        LogLevel level = LogLevel.Warning,
        string message = "Something happened",
        int minutes = 0,
        string? exception = null,
        string? category = "WebWayCMS.Test",
        IReadOnlyDictionary<string, string?>? properties = null) =>
        new(T0.AddMinutes(minutes), level, message, "Something {What}", exception, category, "/path", "trace-1", "host-a",
            properties ?? new Dictionary<string, string?>());

    [Test]
    public void Constructor_NullContext_Throws() =>
        Assert.That(() => new EfLogEntryStore(null!), Throws.ArgumentNullException);

    [Test]
    public void WriteAsync_NullEntries_Throws() =>
        Assert.That(() => _store.WriteAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task WriteAsync_Empty_WritesNothing()
    {
        await _store.WriteAsync([]);
        Assert.That(_ctx.Set<LogEntryDTO>().Count(), Is.Zero);
    }

    [Test]
    public async Task WriteAsync_ThenGet_RoundTripsEveryField()
    {
        var properties = new Dictionary<string, string?> { ["What"] = "it", ["Empty"] = null };
        await _store.WriteAsync([Entry(LogLevel.Error, exception: "boom", properties: properties)]);

        var id = _ctx.Set<LogEntryDTO>().Single().Id;
        using var fresh = TestContexts.Logging(_db);
        var stored = await new EfLogEntryStore(fresh).GetAsync(id);

        Assert.That(stored, Is.Not.Null);
        var e = stored!.Entry;
        Assert.Multiple(() =>
        {
            Assert.That(stored.Id, Is.EqualTo(id));
            Assert.That(e.Timestamp, Is.EqualTo(T0));
            Assert.That(e.Timestamp.Offset, Is.EqualTo(TimeSpan.Zero));
            Assert.That(e.Level, Is.EqualTo(LogLevel.Error));
            Assert.That(e.Message, Is.EqualTo("Something happened"));
            Assert.That(e.MessageTemplate, Is.EqualTo("Something {What}"));
            Assert.That(e.Exception, Is.EqualTo("boom"));
            Assert.That(e.Category, Is.EqualTo("WebWayCMS.Test"));
            Assert.That(e.RequestPath, Is.EqualTo("/path"));
            Assert.That(e.TraceId, Is.EqualTo("trace-1"));
            Assert.That(e.MachineName, Is.EqualTo("host-a"));
            Assert.That(e.Properties, Is.EqualTo(properties));
        });
    }

    [Test]
    public async Task WriteAsync_ClearsTheChangeTracker()
    {
        await _store.WriteAsync([Entry()]);
        Assert.That(_ctx.ChangeTracker.Entries().Count(), Is.Zero);
    }

    [Test]
    public void ToRow_StoresLevelNameAndValue_AndNoPropertiesAsNull()
    {
        var row = EfLogEntryStore.ToRow(Entry(LogLevel.Critical));
        Assert.Multiple(() =>
        {
            Assert.That(row.Level, Is.EqualTo("Critical"));
            Assert.That(row.LevelValue, Is.EqualTo((int)LogLevel.Critical));
            Assert.That(row.PropertiesJson, Is.Null);
        });
    }

    [Test]
    public void ToRow_NullMessageAndProperties_StoredAsEmptyAndNull()
    {
        var row = EfLogEntryStore.ToRow(Entry() with { Message = null!, Properties = null! });
        Assert.Multiple(() =>
        {
            Assert.That(row.Message, Is.Empty);
            Assert.That(row.PropertiesJson, Is.Null);
        });
    }

    [Test]
    public void ToRow_TruncatesBoundedColumns()
    {
        var row = EfLogEntryStore.ToRow(Entry() with
        {
            Category = new string('c', 600),
            RequestPath = new string('p', 3000),
            TraceId = new string('t', 100),
            MachineName = new string('m', 300),
        });
        Assert.Multiple(() =>
        {
            Assert.That(row.Category, Has.Length.EqualTo(512));
            Assert.That(row.RequestPath, Has.Length.EqualTo(2048));
            Assert.That(row.TraceId, Has.Length.EqualTo(64));
            Assert.That(row.MachineName, Has.Length.EqualTo(256));
        });
    }

    [Test]
    public void ToStored_UnknownLevelValueAndBadProperties_FallBack()
    {
        var stored = EfLogEntryStore.ToStored(new LogEntryDTO
        {
            Id = 7, TimestampUtc = T0.UtcDateTime, Level = "?", LevelValue = 99, Message = "m", PropertiesJson = "not json"
        });
        Assert.Multiple(() =>
        {
            Assert.That(stored.Entry.Level, Is.EqualTo(LogLevel.None));
            Assert.That(stored.Entry.Properties, Is.Empty);
        });
    }

    [Test]
    public void ToStored_NullJsonObject_HasNoProperties()
    {
        var stored = EfLogEntryStore.ToStored(new LogEntryDTO { Message = "m", PropertiesJson = "null" });
        Assert.That(stored.Entry.Properties, Is.Empty);
    }

    [Test]
    public async Task GetAsync_Unknown_ReturnsNull() =>
        Assert.That(await _store.GetAsync(12345), Is.Null);

    [Test]
    public void ListAsync_NullQuery_Throws() =>
        Assert.That(() => _store.ListAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task ListAsync_NoFilter_NewestFirstWithTotal()
    {
        await _store.WriteAsync([Entry(message: "old", minutes: 0), Entry(message: "new", minutes: 5), Entry(message: "mid", minutes: 2)]);

        var page = await _store.ListAsync(new LogEntryQuery());

        Assert.Multiple(() =>
        {
            Assert.That(page.Total, Is.EqualTo(3));
            Assert.That(page.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "new", "mid", "old" }));
        });
    }

    [Test]
    public async Task ListAsync_SameTimestamp_NewestIdFirst()
    {
        await _store.WriteAsync([Entry(message: "first")]);
        await _store.WriteAsync([Entry(message: "second")]);

        var page = await _store.ListAsync(new LogEntryQuery());

        Assert.That(page.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "second", "first" }));
    }

    [Test]
    public async Task ListAsync_MinimumLevel_KeepsThatLevelAndAbove()
    {
        await _store.WriteAsync([Entry(LogLevel.Information), Entry(LogLevel.Warning), Entry(LogLevel.Critical)]);

        var page = await _store.ListAsync(new LogEntryQuery { MinimumLevel = LogLevel.Warning });

        Assert.That(page.Items.Select(i => i.Entry.Level), Is.EquivalentTo(new[] { LogLevel.Warning, LogLevel.Critical }));
    }

    [Test]
    public async Task ListAsync_FromAndTo_AreInclusive()
    {
        await _store.WriteAsync([Entry(message: "a", minutes: 0), Entry(message: "b", minutes: 1), Entry(message: "c", minutes: 2)]);

        var page = await _store.ListAsync(new LogEntryQuery { From = T0.AddMinutes(1), To = T0.AddMinutes(1) });

        Assert.That(page.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "b" }));
    }

    [Test]
    public async Task ListAsync_Text_MatchesMessageExceptionOrCategory_CaseInsensitive()
    {
        await _store.WriteAsync([
            Entry(message: "Disk FULL"),
            Entry(message: "x", exception: "System.IO.IOException: disk full"),
            Entry(message: "y", category: "Disk.Monitor"),
            Entry(message: "z", category: null),
        ]);

        var page = await _store.ListAsync(new LogEntryQuery { Text = "  disk " });

        Assert.That(page.Items.Select(i => i.Entry.Message), Is.EquivalentTo(new[] { "Disk FULL", "x", "y" }));
    }

    [Test]
    public async Task ListAsync_Category_MatchesCategoryOnly()
    {
        await _store.WriteAsync([
            Entry(message: "category match", category: "Microsoft.EntityFrameworkCore"),
            Entry(message: "entityframeworkcore in message", category: "Other"),
            Entry(message: "no category", category: null),
        ]);

        var page = await _store.ListAsync(new LogEntryQuery { Category = "entityframework" });

        Assert.That(page.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "category match" }));
    }

    [Test]
    public async Task ListAsync_Paging_SkipsAndTakes_TotalCountsAll()
    {
        await _store.WriteAsync(Enumerable.Range(0, 5).Select(i => Entry(message: $"m{i}", minutes: i)).ToList());

        var page = await _store.ListAsync(new LogEntryQuery { Skip = 1, Take = 2 });

        Assert.Multiple(() =>
        {
            Assert.That(page.Total, Is.EqualTo(5));
            Assert.That(page.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "m3", "m2" }));
        });
    }
}
