using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsDatabaseHealthCheckTests
{
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();

    private ITenantDatabase _databases = null!;
    private ISiteRegistry _sites = null!;
    private ITenantSecretPolicy _secrets = null!;

    [SetUp]
    public void SetUp()
    {
        _databases = Substitute.For<ITenantDatabase>();
        _databases.ProbeAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((string?)null);
        _sites = Substitute.For<ISiteRegistry>();
        _sites.TenantIds.Returns([TenantDefaults.DefaultTenantId, TenantA, TenantB]);
        _secrets = Substitute.For<ITenantSecretPolicy>();
        _secrets.Refusal.Returns((string?)null);
    }

    private Task<HealthCheckResult> CheckAsync(TenancyOptions? tenancy = null)
        => new CmsDatabaseHealthCheck(_databases, _sites, _secrets, Options.Create(tenancy ?? new TenancyOptions())).CheckHealthAsync(new HealthCheckContext());

    private void Down(Guid tenant) => _databases.ProbeAsync(tenant, Arg.Any<CancellationToken>()).Returns("not migrated");

    private static TenancyOptions Isolated => new()
    {
        Mode = "Isolated",
        Tenants = [new() { TenantId = TenantA, ConnectionString = "a" }, new() { TenantId = TenantB, ConnectionString = "b" }]
    };

    [Test]
    public async Task EverythingAnswers_IsHealthy()
    {
        Assert.That((await CheckAsync()).Status, Is.EqualTo(HealthStatus.Healthy));
        Assert.That((await CheckAsync(Isolated)).Status, Is.EqualTo(HealthStatus.Healthy));
    }

    [Test]
    public async Task TheMainDatabaseIsDown_IsUnhealthy()
    {
        Down(TenantDefaults.DefaultTenantId);

        var result = await CheckAsync();

        Assert.That((result.Status, result.Description), Is.EqualTo((HealthStatus.Unhealthy, "not migrated")));
    }

    [Test]
    public async Task ATenantsDatabaseIsDown_IsOnlyDegraded()
    {
        _databases.ProbeAsync(TenantB, Arg.Any<CancellationToken>()).Returns(Task.FromException<string?>(new TimeoutException("slow")));

        var result = await CheckAsync();

        Assert.That(result.Status, Is.EqualTo(HealthStatus.Degraded));
        Assert.That(result.Data, Is.EqualTo(new Dictionary<string, object> { [TenantB.ToString()] = "slow" }));
        Assert.That((await CheckAsync(new TenancyOptions { Served = [TenantA.ToString()] })).Status, Is.EqualTo(HealthStatus.Healthy), "not served here");
    }

    [Test]
    public async Task TenantsWithUnprotectedSecrets_AreUnhealthy()
    {
        _secrets.Refusal.Returns("no certificate");

        Assert.That((await CheckAsync()).Status, Is.EqualTo(HealthStatus.Unhealthy));
        _sites.TenantIds.Returns([TenantDefaults.DefaultTenantId]);
        Assert.That((await CheckAsync()).Status, Is.EqualTo(HealthStatus.Healthy));
    }

    [Test]
    public async Task AnIsolatedHost_IsUnhealthyOnlyWhenNoTenantAnswers()
    {
        Down(TenantDefaults.DefaultTenantId);
        Down(TenantA);
        Assert.That((await CheckAsync(Isolated)).Status, Is.EqualTo(HealthStatus.Degraded));

        Down(TenantB);
        Assert.That((await CheckAsync(Isolated)).Status, Is.EqualTo(HealthStatus.Unhealthy));
    }

    [Test]
    public void NullArguments_Throw()
    {
        var options = Options.Create(new TenancyOptions());
        Assert.That(() => new CmsDatabaseHealthCheck(null!, _sites, _secrets, options), Throws.ArgumentNullException);
        Assert.That(() => new CmsDatabaseHealthCheck(_databases, null!, _secrets, options), Throws.ArgumentNullException);
        Assert.That(() => new CmsDatabaseHealthCheck(_databases, _sites, null!, options), Throws.ArgumentNullException);
        Assert.That(() => new CmsDatabaseHealthCheck(_databases, _sites, _secrets, null!), Throws.ArgumentNullException);
    }
}
