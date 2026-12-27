using System.Security.Claims;

using ModelContextProtocol;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class TenantToolsetTests
{
    private const string Secret = "Host=db;Password=secret";

    private readonly TenantDTO _tenant = new() { Id = Guid.NewGuid(), Name = "T", ConnectionString = Secret };
    private ITenantService _tenants = null!;
    private ISiteGrantService _grants = null!;

    [SetUp]
    public void SetUp()
    {
        _tenants = Substitute.For<ITenantService>();
        _tenants.ListAsync(Arg.Any<CancellationToken>()).Returns([_tenant]);
        _tenants.GetAsync(_tenant.Id, Arg.Any<CancellationToken>()).Returns(_tenant);
        _tenants.CreateAsync(default!, default).ReturnsForAnyArgs(_tenant);
        _tenants.UpdateAsync(default!).ReturnsForAnyArgs((true, (string?)null));
        _tenants.SetStateAsync(default, default).ReturnsForAnyArgs((true, (string?)null));
        _grants = Substitute.For<ISiteGrantService>();
        _grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private TenantToolset Tools() => new(_tenants, TestCaller.Admin, _grants);

    [Test]
    public void Constructor_NullArguments_Throw()
        => Assert.Multiple(() =>
        {
            Assert.That(() => new TenantToolset(null!, TestCaller.Admin), Throws.ArgumentNullException);
            Assert.That(() => new TenantToolset(_tenants, null!), Throws.ArgumentNullException);
        });

    [Test]
    public async Task EveryTool_NeedsASystemAdmin()
    {
        _grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(false);

        Assert.Multiple(() =>
        {
            Assert.That(() => Tools().ListTenants(), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().CreateTenant("T", Secret), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().UpdateTenant(_tenant.Id, "X"), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().SetTenantState(_tenant.Id, "Disabled"), Throws.InstanceOf<McpException>());
        });
        await _tenants.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
        await _tenants.DidNotReceiveWithAnyArgs().UpdateAsync(default!);
        await _tenants.DidNotReceiveWithAnyArgs().SetStateAsync(default, default);
    }

    [Test]
    public async Task Results_NeverHoldTheConnectionString()
    {
        var expected = new McpTenantInfo(_tenant.Id, "T", false, "Active");

        Assert.That(await Tools().ListTenants(), Is.EqualTo(new[] { expected }));
        Assert.That(await Tools().CreateTenant("T", Secret), Is.EqualTo(expected));
        Assert.That(await Tools().UpdateTenant(_tenant.Id), Is.EqualTo(expected));
        Assert.That(await Tools().SetTenantState(_tenant.Id, "disabled"), Is.EqualTo(expected));
        await _tenants.Received(1).SetStateAsync(_tenant.Id, TenantState.Disabled, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UpdateTenant_KeepsWhatIsOmitted()
    {
        await Tools().UpdateTenant(_tenant.Id, "New");
        await Tools().UpdateTenant(_tenant.Id, connectionString: "Host=other");

        await _tenants.Received(1).UpdateAsync(Arg.Is<TenantDTO>(t => t.Name == "New" && t.ConnectionString == Secret), Arg.Any<CancellationToken>());
        await _tenants.Received(1).UpdateAsync(Arg.Is<TenantDTO>(t => t.Name == "T" && t.ConnectionString == "Host=other"), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Failures_ReachTheCaller()
    {
        _tenants.CreateAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("Not on this host."));
        _tenants.UpdateAsync(default!).ReturnsForAnyArgs((false, "In use."));
        _tenants.SetStateAsync(default, default).ReturnsForAnyArgs((false, "Not the default."));

        Assert.Multiple(() =>
        {
            Assert.That(() => Tools().CreateTenant("T", Secret), Throws.InstanceOf<McpException>().With.Message.EqualTo("Not on this host."));
            Assert.That(() => Tools().UpdateTenant(_tenant.Id), Throws.InstanceOf<McpException>().With.Message.EqualTo("In use."));
            Assert.That(() => Tools().UpdateTenant(Guid.NewGuid()), Throws.InstanceOf<McpException>().With.Message.Contains("No tenant found"));
            Assert.That(() => Tools().SetTenantState(_tenant.Id, "Active"), Throws.InstanceOf<McpException>().With.Message.EqualTo("Not the default."));
            Assert.That(() => Tools().SetTenantState(_tenant.Id, "Gone"), Throws.InstanceOf<McpException>().With.Message.Contains("Unknown tenant state"));
        });
    }
}
