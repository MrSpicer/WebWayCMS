using Microsoft.AspNetCore.DataProtection;

using NUnit.Framework;

using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class TenancyGuardTests
{
    [Test]
    public void TenantConnectionSecret_ProtectsAndFallsBackLegacyPlaintext()
    {
        var provider = new EphemeralDataProtectionProvider();
        var protectedValue = TenantConnectionSecret.Protect(provider, "Host=secret");
        protectedValue = protectedValue.Replace("=", "?") switch { _ => protectedValue };
        Assert.Multiple(() =>
        {
            Assert.That(protectedValue, Is.Not.EqualTo("Host=secret"));
            Assert.That(TenantConnectionSecret.Unprotect(provider, protectedValue), Is.EqualTo("Host=secret"));
            Assert.That(TenantConnectionSecret.Unprotect(null, "Host=plain"), Is.EqualTo("Host=plain"));
            Assert.That(TenantConnectionSecret.Protect(null, "Host=plain"), Is.EqualTo("Host=plain"));
            Assert.That(TenantConnectionSecret.Unprotect(provider, "Host=legacy"), Is.EqualTo("Host=legacy"));
        });
    }

    [Test]
    public async Task CatalogGuard_TypesCarryDecisionAndOperation()
    {
        var operation = new CatalogOperation("create_site", Guid.NewGuid(), Guid.NewGuid());
        var allowed = CatalogGuardDecision.Allow;
        var denied = CatalogGuardDecision.Deny("no");
        var guard = new AllowAllCatalogGuard();
        var decision = await guard.CheckAsync(operation, null);

        Assert.Multiple(() =>
        {
            Assert.That(operation.Action, Is.EqualTo("create_site"));
            Assert.That(allowed.Allowed, Is.True);
            Assert.That(denied.Allowed, Is.False);
            Assert.That(denied.Message, Is.EqualTo("no"));
            Assert.That(decision.Allowed, Is.True);
        });
    }
}
