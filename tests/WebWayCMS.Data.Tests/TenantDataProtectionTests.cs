using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class TenantDataProtectionTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private readonly InMemoryDatabaseRoot _root = new();

    private TenantDataProtection NewRings() => new((o, connection) => o.UseInMemoryDatabase(connection, _root));

    private int KeysIn(string connection)
    {
        using var context = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(connection, _root).Options);
        return context.DataProtectionKeys.Count();
    }

    [Test]
    public async Task ATenantsKeys_AreInItsOwnDatabase_AndReadByAnotherHost()
    {
        using var rings = NewRings();
        await rings.EnsureKeyRingAsync(Tenant, "one");
        var secret = (await rings.GetAsync(Tenant, "one")).CreateProtector("p").Protect("hunter2");

        using var otherHost = NewRings();
        var read = (await otherHost.GetAsync(Tenant, "one")).CreateProtector("p").Unprotect(secret);

        Assert.That((KeysIn("one"), read), Is.EqualTo((1, "hunter2")));
    }

    [Test]
    public async Task AnotherDatabase_IsAnotherRing()
    {
        using var rings = NewRings();
        var first = await rings.GetAsync(Tenant, "two");
        var same = await rings.GetAsync(Tenant, "two");
        await rings.EnsureKeyRingAsync(Tenant, "three");

        Assert.Multiple(async () =>
        {
            Assert.That(same, Is.SameAs(first));
            Assert.That(await rings.GetAsync(Tenant, "three"), Is.Not.SameAs(first));
            Assert.That(KeysIn("three"), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OnPostgres_TheRingIsOpenedLazily()
    {
        Assert.That(() => new TenantDataProtection((IOptions<TenancyOptions>)null!), Throws.ArgumentNullException);
        using var rings = new TenantDataProtection(Options.Create(new TenancyOptions()));

        Assert.That(await rings.GetAsync(Tenant, "Host=127.0.0.1;Port=1;Timeout=1"), Is.Not.Null);
        Assert.That(async () => await rings.EnsureKeyRingAsync(Tenant, "Host=127.0.0.1;Port=1;Timeout=1"), Throws.Exception);
    }
}
