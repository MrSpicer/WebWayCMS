using NUnit.Framework;

using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class TenancyOptionsTests
{
    private static TenancyOptions.ServedTenant Tenant(Guid? id = null, string connection = "Host=t")
        => new() { TenantId = id ?? Guid.NewGuid(), ConnectionString = connection };

    [TestCase("Catalog", true, false, true)]
    [TestCase("Catalog", false, false, false)]
    [TestCase("isolated", true, true, false)]
    [TestCase("nonsense", true, false, true)]
    public void Mode_AndProvision_DecideWhatTheHostDoes(string mode, bool provision, bool isolated, bool prepares)
    {
        var options = new TenancyOptions { Mode = mode, Provision = provision };

        Assert.That((options.IsIsolated, options.PreparesDatabases), Is.EqualTo((isolated, prepares)));
    }

    [Test]
    public void Validate_NamesWhatIsWrong()
    {
        var id = Guid.NewGuid();
        Assert.Multiple(() =>
        {
            Assert.That(new TenancyOptions().Validate(), Is.Null);
            Assert.That(new TenancyOptions { MaxPoolSize = 0 }.Validate(), Does.Contain("MaxPoolSize"));
            Assert.That(new TenancyOptions { ReconcileInterval = TimeSpan.FromSeconds(-1) }.Validate(), Does.Contain("ReconcileInterval"));
            Assert.That(new TenancyOptions { Mode = "Isolated" }.Validate(), Does.Contain("Tenancy:Tenants"));
            Assert.That(new TenancyOptions { Mode = "Isolated", Tenants = [Tenant(Guid.Empty)] }.Validate(), Does.Contain("TenantId"));
            Assert.That(new TenancyOptions { Mode = "Isolated", Tenants = [Tenant(connection: " ")] }.Validate(), Does.Contain("ConnectionString"));
            Assert.That(new TenancyOptions { Mode = "Isolated", Tenants = [Tenant(id), Tenant(id)] }.Validate(), Does.Contain("twice"));
            Assert.That(new TenancyOptions { Mode = "Isolated", Tenants = [Tenant(), Tenant()] }.Validate(), Is.Null);
        });
    }

    [Test]
    public void PoolLimit_AppliesUnlessTheConnectionStringSetsOne()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TenantConnectionPool.Limit("Host=t", 7), Does.Contain("Maximum Pool Size=7"));
            Assert.That(TenantConnectionPool.Limit("Host=t;Maximum Pool Size=50", 7), Is.EqualTo("Host=t;Maximum Pool Size=50"));
            Assert.That(TenantConnectionPool.Limit("Host=t;Minimum Pool Size=9", 7), Does.Contain("Maximum Pool Size=9"));
            Assert.That(TenantConnectionPool.Limit("Host=t", 7), Is.EqualTo(TenantConnectionPool.Limit("Host=t", 7)), "one string, one pool");
        });
    }
}
