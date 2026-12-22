using Microsoft.Extensions.Logging;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Mcp;
using WebWayCMS.Tests.Shared;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class LogToolsetTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private ILogEntryStore _logs = null!;
    private LogToolset _tools = null!;

    [SetUp]
    public void SetUp()
    {
        _logs = Substitute.For<ILogEntryStore>();
        _tools = new LogToolset(_logs, TestCaller.Admin, permissions: new RolePermissions());
    }

    private static StoredLogEntry Stored(long id, string? exception = null) => new(id, new CmsLogEntry(
        T, LogLevel.Error, "msg", "tmpl", exception, "Cat", "/p", "tr", "host",
        new Dictionary<string, string?> { ["K"] = "V" }));

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new LogToolset(null!, TestCaller.Admin), Throws.ArgumentNullException);
            Assert.That(() => new LogToolset(_logs, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListLogs_PassesNormalizedFilters_AndTruncatesLongExceptions()
    {
        var longException = new string('x', LogToolset.ListExceptionLimit + 10);
        _logs.ListAsync(Arg.Any<LogEntryQuery>(), Arg.Any<CancellationToken>())
            .Returns(new LogEntryPage([Stored(1, longException), Stored(2, "short"), Stored(3)], 7));

        var page = await _tools.ListLogs("Warning", "2026-12-11T08:00", "2026-12-11T09:00:00+01:00", " disk ", "Ef", -1, 999);

        Assert.Multiple(() =>
        {
            Assert.That(page.Total, Is.EqualTo(7));
            Assert.That((page.Skip, page.Take), Is.EqualTo((0, LogEntryQuery.MaxTake)));
            Assert.That(page.Items[0].Exception, Has.Length.EqualTo(LogToolset.ListExceptionLimit));
            Assert.That(page.Items[0].ExceptionTruncated, Is.True);
            Assert.That(page.Items[1].Exception, Is.EqualTo("short"));
            Assert.That(page.Items[1].ExceptionTruncated, Is.False);
            Assert.That(page.Items[2].Exception, Is.Null);
            Assert.That(page.Items[2].ExceptionTruncated, Is.False);
            Assert.That(page.Items[0].Properties, Is.Null);
            Assert.That(page.Items[0].Level, Is.EqualTo("Error"));
        });
        await _logs.Received(1).ListAsync(Arg.Is<LogEntryQuery>(q =>
                q.MinimumLevel == LogLevel.Warning
                && q.From == T
                && q.To == T
                && q.Text == "disk"
                && q.Category == "Ef"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ListLogs_NoFilters_UsesDefaults()
    {
        _logs.ListAsync(Arg.Any<LogEntryQuery>(), Arg.Any<CancellationToken>()).Returns(new LogEntryPage([], 0));

        var page = await _tools.ListLogs();

        Assert.That((page.Skip, page.Take), Is.EqualTo((0, LogEntryQuery.DefaultTake)));
        await _logs.Received(1).ListAsync(Arg.Is<LogEntryQuery>(q =>
            q.MinimumLevel == null && q.From == null && q.To == null && q.Text == null && q.Category == null),
            Arg.Any<CancellationToken>());
    }

    [TestCase("loud")]
    [TestCase("none")]
    [TestCase("3")]
    [TestCase("42")]
    public void ListLogs_UnknownLevel_IsRefused(string level) =>
        Assert.That(async () => await _tools.ListLogs(minLevel: level),
            Throws.TypeOf<McpException>().With.Message.Contains("Unknown level"));

    [Test]
    public void ListLogs_UnreadableTime_IsRefused() =>
        Assert.That(async () => await _tools.ListLogs(fromUtc: "yesterday"),
            Throws.TypeOf<McpException>().With.Message.Contains("fromUtc"));

    [Test]
    public async Task GetLog_ReturnsTheWholeEntry()
    {
        var longException = new string('x', LogToolset.ListExceptionLimit + 10);
        _logs.GetAsync(3, Arg.Any<CancellationToken>()).Returns(Stored(3, longException));

        var entry = await _tools.GetLog(3);

        Assert.Multiple(() =>
        {
            Assert.That(entry.Id, Is.EqualTo(3));
            Assert.That(entry.Exception, Is.EqualTo(longException));
            Assert.That(entry.ExceptionTruncated, Is.False);
            Assert.That(entry.Properties!["K"], Is.EqualTo("V"));
            Assert.That((entry.Message, entry.MessageTemplate, entry.Category, entry.RequestPath, entry.TraceId, entry.MachineName),
                Is.EqualTo(("msg", "tmpl", "Cat", "/p", "tr", "host")));
            Assert.That(entry.Timestamp, Is.EqualTo(T));
        });
    }

    [Test]
    public void GetLog_Missing_IsRefused() =>
        Assert.That(async () => await _tools.GetLog(404), Throws.TypeOf<McpException>().With.Message.Contains("404"));

    [Test]
    public void Tools_RequireTheLogsPermission()
    {
        var tools = new LogToolset(_logs, TestCaller.Editor, permissions: new RolePermissions());
        Assert.Multiple(() =>
        {
            Assert.That(async () => await tools.ListLogs(), Throws.TypeOf<McpException>());
            Assert.That(async () => await tools.GetLog(1), Throws.TypeOf<McpException>());
        });
    }
}
