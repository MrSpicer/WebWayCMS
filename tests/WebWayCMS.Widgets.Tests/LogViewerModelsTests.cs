using Microsoft.Extensions.Logging;

using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Widgets.Configuration;
using WebWayCMS.Widgets.Models;

namespace WebWayCMS.Widgets.Tests;

[TestFixture]
public class LogViewerModelsTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 11, 8, 5, 0, TimeSpan.Zero);

    private static StoredLogEntry Item(long id) =>
        new(id, new CmsLogEntry(T, LogLevel.Warning, "m", null, null, null, null, null, null, new Dictionary<string, string?>()));

    [Test]
    public void DetailUrl_AppendsEntrySegment() =>
        Assert.That(LogViewerRoutes.DetailUrl("/wadmin/logs/", 42), Is.EqualTo("/wadmin/logs/entry/42"));

    [Test]
    public void ListUrl_IncludesOnlySetFilters()
    {
        var filter = new LogFilter(LogLevel.Error, T, T.AddHours(1), "disk full");
        Assert.Multiple(() =>
        {
            Assert.That(LogViewerRoutes.ListUrl("/wadmin/logs", LogFilter.None, 0), Is.EqualTo("/wadmin/logs"));
            Assert.That(LogViewerRoutes.ListUrl("", LogFilter.None, 0), Is.EqualTo("/"));
            Assert.That(LogViewerRoutes.ListUrl("/l", filter, 50),
                Is.EqualTo("/l?level=error&from=2026-12-11T08%3A05&to=2026-12-11T09%3A05&q=disk%20full&skip=50"));
            Assert.That(LogViewerRoutes.ListUrl("/l", filter with { Text = " " }, 0), Does.Not.Contain("q="));
        });
    }

    [Test]
    public void ParseFilter_ReadsValidValues_AsUtc()
    {
        var filter = LogViewerRoutes.ParseFilter("Warning", "2026-12-11T08:05", "2026-12-11T09:05", "  boom ");
        Assert.Multiple(() =>
        {
            Assert.That(filter.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(filter.From, Is.EqualTo(T));
            Assert.That(filter.To, Is.EqualTo(T.AddHours(1)));
            Assert.That(filter.Text, Is.EqualTo("boom"));
            Assert.That(filter.IsActive, Is.True);
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("none")]
    [TestCase("loud")]
    [TestCase("42")]
    public void ParseFilter_UnusableLevel_IsIgnored(string? level) =>
        Assert.That(LogViewerRoutes.ParseFilter(level, null, null, null).Level, Is.Null);

    [Test]
    public void ParseFilter_UnreadableValues_AreIgnored()
    {
        var filter = LogViewerRoutes.ParseFilter(null, "yesterday", "", " ");
        Assert.Multiple(() =>
        {
            Assert.That(filter, Is.EqualTo(LogFilter.None));
            Assert.That(filter.IsActive, Is.False);
        });
    }

    [TestCase(LogLevel.Error, null, null, null)]
    [TestCase(null, true, null, null)]
    [TestCase(null, null, true, null)]
    [TestCase(null, null, null, "x")]
    public void LogFilter_IsActive_WhenAnyFilterIsSet(LogLevel? level, bool? from, bool? to, string? text) =>
        Assert.That(new LogFilter(level, from == true ? T : null, to == true ? T : null, text).IsActive, Is.True);

    [Test]
    public void LogListViewModel_Pager()
    {
        var first = new LogListViewModel { ListUrl = "/l", Page = new LogEntryPage([Item(1), Item(2)], 5), Skip = 0, Take = 2 };
        var middle = new LogListViewModel
        {
            ListUrl = "/l", Filter = new LogFilter(LogLevel.Error, null, null, null),
            Page = new LogEntryPage([Item(3), Item(4)], 5), Skip = 2, Take = 2
        };
        var last = new LogListViewModel { ListUrl = "/l", Page = new LogEntryPage([Item(5)], 5), Skip = 4, Take = 2 };
        var empty = new LogListViewModel();

        Assert.Multiple(() =>
        {
            Assert.That(first.PreviousPageUrl, Is.Null);
            Assert.That(first.NextPageUrl, Is.EqualTo("/l?skip=2"));
            Assert.That(middle.PreviousPageUrl, Is.EqualTo("/l?level=error"));
            Assert.That(middle.NextPageUrl, Is.EqualTo("/l?level=error&skip=4"));
            Assert.That(last.NextPageUrl, Is.Null);
            Assert.That(first.DetailUrl(7), Is.EqualTo("/l/entry/7"));
            Assert.That(empty.Page.Total, Is.Zero);
            Assert.That(empty.Take, Is.EqualTo(LogEntryQuery.DefaultTake));
            Assert.That(empty.Filter, Is.EqualTo(LogFilter.None));
        });
    }

    [Test]
    public void LogDetailViewModel_Defaults()
    {
        var vm = new LogDetailViewModel();
        Assert.Multiple(() =>
        {
            Assert.That(vm.Entry, Is.Null);
            Assert.That(vm.ListUrl, Is.Empty);
        });
    }

    [TestCase(null, LogEntryQuery.DefaultTake)]
    [TestCase(0, LogEntryQuery.DefaultTake)]
    [TestCase(10, 10)]
    [TestCase(1000, LogEntryQuery.MaxTake)]
    public void LogViewerWidgetConfiguration_EffectivePageSize(int? size, int expected) =>
        Assert.That(new LogViewerWidgetConfiguration { PageSize = size }.EffectivePageSize, Is.EqualTo(expected));
}
