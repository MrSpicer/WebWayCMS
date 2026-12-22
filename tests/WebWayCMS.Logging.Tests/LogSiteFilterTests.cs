using System.Security.Claims;

using Microsoft.Extensions.Logging;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Tests.Shared;

namespace WebWayCMS.Logging.Tests;

[TestFixture]
public class LogSiteFilterTests
{
    private sealed class Caller(ClaimsPrincipal? user) : WebWayCMS.Mcp.IMcpCaller
    {
        public ClaimsPrincipal? User { get; } = user;
    }

    private static ClaimsPrincipal Principal(bool systemAdmin)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, "Admin") };
        if (systemAdmin)
            claims.Add(new Claim("wwc:system_admin", "true"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static StoredLogEntry Entry(long id, Guid? site) => new(id, new CmsLogEntry(
        DateTimeOffset.UtcNow, LogLevel.Warning, "m", null, null, null, null, null, null,
        new Dictionary<string, string?>()) { SiteId = site });

    [Test]
    public async Task ListAndGet_FilterBySiteForNonSystemAdmins()
    {
        var site = Guid.NewGuid();
        var store = Substitute.For<ILogEntryStore>();
        LogEntryQuery? seen = null;
        store.ListAsync(Arg.Any<LogEntryQuery>(), Arg.Any<CancellationToken>())
            .Returns(call => { seen = call.Arg<LogEntryQuery>(); return new LogEntryPage([], 0); });
        var siteContext = Substitute.For<ISiteContext>();
        siteContext.SiteId.Returns(site);
        var tools = new WebWayCMS.Mcp.LogToolset(store, new Caller(Principal(false)), siteContext, new RolePermissions());

        await tools.ListLogs(ct: default);

        Assert.That(seen!.SiteId, Is.EqualTo(site));

        store.GetAsync(1, Arg.Any<CancellationToken>()).Returns(Entry(1, site));
        store.GetAsync(2, Arg.Any<CancellationToken>()).Returns(Entry(2, Guid.NewGuid()));
        Assert.That((await tools.GetLog(1)).Id, Is.EqualTo(1));
        Assert.That(async () => await tools.GetLog(2), Throws.InstanceOf<ModelContextProtocol.McpException>());
    }

    [Test]
    public async Task SystemAdmin_SeesEverySite_AndMissingSiteFails()
    {
        var store = Substitute.For<ILogEntryStore>();
        LogEntryQuery? seen = null;
        store.ListAsync(Arg.Any<LogEntryQuery>(), Arg.Any<CancellationToken>())
            .Returns(call => { seen = call.Arg<LogEntryQuery>(); return new LogEntryPage([], 0); });
        var site = Guid.NewGuid();
        store.GetAsync(1, Arg.Any<CancellationToken>()).Returns(Entry(1, Guid.NewGuid()));
        var system = new WebWayCMS.Mcp.LogToolset(store, new Caller(Principal(true)), Substitute.For<ISiteContext>(), new RolePermissions());
        await system.ListLogs(ct: default);
        Assert.That(seen!.SiteId, Is.Null);
        Assert.That((await system.GetLog(1)).Id, Is.EqualTo(1));

        var noSite = Substitute.For<ISiteContext>();
        noSite.SiteId.Returns((Guid?)null);
        var restricted = new WebWayCMS.Mcp.LogToolset(store, new Caller(Principal(false)), noSite, new RolePermissions());
        Assert.Multiple(async () =>
        {
            Assert.That(async () => await restricted.ListLogs(ct: default), Throws.InstanceOf<ModelContextProtocol.McpException>());
            Assert.That(async () => await restricted.GetLog(1), Throws.InstanceOf<ModelContextProtocol.McpException>());
        });
    }
}
