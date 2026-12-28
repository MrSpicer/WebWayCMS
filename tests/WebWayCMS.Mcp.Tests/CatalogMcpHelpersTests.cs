using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class CatalogMcpHelpersTests
{
    [Test]
    public void WithoutAUserOrAGrantService_NobodyIsAnAdmin()
        => Assert.Multiple(() =>
        {
            foreach (var caller in new IMcpCaller?[] { null, TestCaller.Anonymous, TestCaller.Editor, TestCaller.Admin })
            {
                Assert.That(() => CatalogMcpHelpers.RequireSystemAdminAsync(caller, null),
                    Throws.InstanceOf<McpException>().With.Message.EqualTo(CatalogMcpHelpers.ForbiddenMessage));
                Assert.That(() => CatalogMcpHelpers.RequireSiteAdminAsync(caller, null, Guid.NewGuid(), null),
                    Throws.InstanceOf<McpException>().With.Message.EqualTo(CatalogMcpHelpers.SiteForbiddenMessage));
            }
        });

    [Test]
    public async Task CheckGuardsAsync_AsksEveryGuard_AndShowsTheRefusal()
    {
        var operation = new CatalogOperation("x");
        var allows = Guard(CatalogGuardDecision.Allow);
        await CatalogMcpHelpers.CheckGuardsAsync(null, operation, null);
        await CatalogMcpHelpers.CheckGuardsAsync([allows], operation, TestCaller.Admin);

        await allows.Received(1).CheckAsync(operation, TestCaller.Admin.User, Arg.Any<CancellationToken>());
        Assert.That(() => CatalogMcpHelpers.CheckGuardsAsync([allows, Guard(CatalogGuardDecision.Deny("Full."))], operation, null),
            Throws.InstanceOf<McpException>().With.Message.EqualTo("Full."));
        Assert.That(() => CatalogMcpHelpers.CheckGuardsAsync([Guard(new CatalogGuardDecision(false))], operation, null),
            Throws.InstanceOf<McpException>().With.Message.EqualTo("The catalog change was refused."));
    }

    [TestCase("Active", true)]
    [TestCase("disabled", true)]
    [TestCase("99", false)]
    [TestCase("nope", false)]
    [TestCase(null, false)]
    public void TryParseState_TakesTheNamesOnly(string? value, bool valid)
        => Assert.That(CatalogMcpHelpers.TryParseState(value, out _), Is.EqualTo(valid));

    [TestCase(null, true, SiteGrantScope.Site)]
    [TestCase("tenant", true, SiteGrantScope.Tenant)]
    [TestCase("System", true, SiteGrantScope.System)]
    [TestCase("99", false, null)]
    [TestCase("nope", false, null)]
    public void TryParseGrantScope_DefaultsToSite(string? value, bool valid, SiteGrantScope? expected)
    {
        Assert.That(CatalogMcpHelpers.TryParseGrantScope(value, out var scope), Is.EqualTo(valid));
        if (valid)
            Assert.That(scope, Is.EqualTo(expected));
    }

    [TestCase(" ", true, SiteSettingScope.Site)]
    [TestCase("tenant", true, SiteSettingScope.Tenant)]
    [TestCase("99", false, null)]
    [TestCase("nope", false, null)]
    public void TryParseSettingScope_DefaultsToSite(string? value, bool valid, SiteSettingScope? expected)
    {
        Assert.That(CatalogMcpHelpers.TryParseSettingScope(value, out var scope), Is.EqualTo(valid));
        if (valid)
            Assert.That(scope, Is.EqualTo(expected));
    }

    private static ICatalogGuard Guard(CatalogGuardDecision decision)
    {
        var guard = Substitute.For<ICatalogGuard>();
        guard.CheckAsync(null!, null).ReturnsForAnyArgs(decision);
        return guard;
    }
}
