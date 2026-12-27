using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using NSubstitute;

using NUnit.Framework;

using Serilog.Events;
using Serilog.Parsing;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Logging;

namespace WebWayCMS.Host.Tests.Logging;

[TestFixture]
public class SerilogLogEntrySinkTests
{
    private static readonly DateTimeOffset Time = new(2026, 12, 11, 9, 30, 0, TimeSpan.Zero);

    private static LogEvent Event(
        LogEventLevel level = LogEventLevel.Warning,
        Exception? exception = null,
        System.Diagnostics.ActivityTraceId? traceId = null,
        params (string Name, object? Value)[] properties)
    {
        var template = new MessageTemplateParser().Parse("Disk {Disk} is {Percent}% full");
        var props = properties.Select(p => new LogEventProperty(p.Name,
            p.Value as LogEventPropertyValue ?? new ScalarValue(p.Value)));
        return new LogEvent(Time, level, exception, template, props, traceId ?? default, default);
    }

    [Test]
    public void Map_CarriesTheEventAndPullsOutWellKnownProperties()
    {
        var entry = SerilogLogEntrySink.Map(
            Event(LogEventLevel.Error, new InvalidOperationException("boom"), null,
                ("Disk", "C:"), ("Percent", 97), ("SourceContext", "WebWayCMS.Disk"),
                ("RequestPath", "/upload"), ("TraceId", "abc"), ("Nothing", null),
                ("Seq", new SequenceValue([new ScalarValue(1), new ScalarValue(2)]))),
            "host-a");

        Assert.Multiple(() =>
        {
            Assert.That(entry.Timestamp, Is.EqualTo(Time));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Error));
            Assert.That(entry.Message, Is.EqualTo("Disk C: is 97% full"));
            Assert.That(entry.MessageTemplate, Is.EqualTo("Disk {Disk} is {Percent}% full"));
            Assert.That(entry.Exception, Does.StartWith("System.InvalidOperationException: boom"));
            Assert.That(entry.Category, Is.EqualTo("WebWayCMS.Disk"));
            Assert.That(entry.RequestPath, Is.EqualTo("/upload"));
            Assert.That(entry.TraceId, Is.EqualTo("abc"));
            Assert.That(entry.MachineName, Is.EqualTo("host-a"));
            Assert.That(entry.Properties["Disk"], Is.EqualTo("C:"));
            Assert.That(entry.Properties["Percent"], Is.EqualTo("97"));
            Assert.That(entry.Properties["Nothing"], Is.Null);
            Assert.That(entry.Properties["Seq"], Is.EqualTo("[1, 2]"));
            Assert.That(entry.Properties.Keys, Has.None.AnyOf("SourceContext", "RequestPath", "TraceId"));
        });
    }

    [Test]
    public void Map_EventTraceId_WinsOverTheProperty_WhichStaysAProperty()
    {
        var traceId = System.Diagnostics.ActivityTraceId.CreateRandom();
        var entry = SerilogLogEntrySink.Map(Event(traceId: traceId, properties: ("TraceId", "other")), "");

        Assert.Multiple(() =>
        {
            Assert.That(entry.TraceId, Is.EqualTo(traceId.ToHexString()));
            Assert.That(entry.Properties["TraceId"], Is.EqualTo("other"));
            Assert.That(entry.MachineName, Is.Null);
            Assert.That(entry.Exception, Is.Null);
        });
    }

    [Test]
    public void RenderLiteral_UnquotesStrings_RendersOtherValues_AndKeepsMissingProperties()
    {
        var template = new MessageTemplateParser().Parse("{Name} has {Items} and {Missing} at {Count:000}");
        var logEvent = new LogEvent(Time, LogEventLevel.Warning, null, template,
            [
                new LogEventProperty("Name", new ScalarValue("disk")),
                new LogEventProperty("Items", new SequenceValue([new ScalarValue("a")])),
                new LogEventProperty("Count", new ScalarValue(7)),
            ]);

        Assert.That(SerilogLogEntrySink.RenderLiteral(logEvent), Is.EqualTo("disk has [\"a\"] and {Missing} at 007"));
    }

    [TestCase(LogEventLevel.Verbose, LogLevel.Trace)]
    [TestCase(LogEventLevel.Debug, LogLevel.Debug)]
    [TestCase(LogEventLevel.Information, LogLevel.Information)]
    [TestCase(LogEventLevel.Warning, LogLevel.Warning)]
    [TestCase(LogEventLevel.Error, LogLevel.Error)]
    [TestCase(LogEventLevel.Fatal, LogLevel.Critical)]
    public void ToLogLevel_MapsEveryLevel(LogEventLevel level, LogLevel expected) =>
        Assert.That(SerilogLogEntrySink.ToLogLevel(level), Is.EqualTo(expected));

    [Test]
    public void Emit_HandsTheEntryToTheQueue()
    {
        var queue = Substitute.For<ILogEntryQueue>();
        new SerilogLogEntrySink(queue, "h").Emit(Event());
        queue.Received(1).TryEnqueue(Arg.Is<CmsLogEntry>(e => e.Level == LogLevel.Warning && e.MachineName == "h"));
    }

    [Test]
    public void Emit_NoQueue_NullEvent_OrWhileTheStoreWrites_DoesNothing()
    {
        var queue = Substitute.For<ILogEntryQueue>();
        var sink = new SerilogLogEntrySink(queue, null!);

        Assert.That(() => new SerilogLogEntrySink(null, "h").Emit(Event()), Throws.Nothing);
        sink.Emit(null!);
        using (LogWriteScope.Enter())
        {
            sink.Emit(Event());
        }

        queue.DidNotReceiveWithAnyArgs().TryEnqueue(default!);
    }

    [Test]
    public void FromServices_UsesTheRegisteredQueue_OrNone()
    {
        var queue = Substitute.For<ILogEntryQueue>();
        var withQueue = new ServiceCollection().AddSingleton(queue).BuildServiceProvider();
        var without = new ServiceCollection().BuildServiceProvider();

        SerilogLogEntrySink.FromServices(withQueue).Emit(Event());
        Assert.Multiple(() =>
        {
            Assert.That(() => SerilogLogEntrySink.FromServices(without).Emit(Event()), Throws.Nothing);
            Assert.That(() => SerilogLogEntrySink.FromServices(null!), Throws.ArgumentNullException);
        });
        queue.Received(1).TryEnqueue(Arg.Is<CmsLogEntry>(e => e.MachineName == Environment.MachineName));
    }

    [Test]
    public void FromServices_TagsWorkOfATenantWithoutASite_WithThatTenant()
    {
        var tenant = Guid.NewGuid();
        var siteTenant = Guid.NewGuid();
        var site = Guid.NewGuid();
        var seen = new List<CmsLogEntry>();
        var queue = Substitute.For<ILogEntryQueue>();
        queue.TryEnqueue(Arg.Do<CmsLogEntry>(seen.Add)).Returns(true);
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantOfSite(site).Returns(siteTenant);
        var scope = new SiteScope();
        var sink = SerilogLogEntrySink.FromServices(new ServiceCollection()
            .AddSingleton(queue).AddSingleton(sites).AddSingleton<ISiteScope>(scope).BuildServiceProvider());

        using (TenantOverrideScope.Use(tenant))
        {
            using (scope.UseNoSite())
                sink.Emit(Event());
            using (scope.Use(site))
                sink.Emit(Event());
        }
        sink.Emit(Event());

        Assert.That(seen.Select(e => (e.TenantId, e.SiteId)), Is.EqualTo(new (Guid?, Guid?)[]
        {
            (tenant, null), (siteTenant, site), (null, null)
        }));
    }
}
