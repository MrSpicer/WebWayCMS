using System.Security.Cryptography;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

/// <summary>An isolated host with two tenants: each protects with the keys in its own database.</summary>
[TestFixture]
public class IsolatedDataProtectionProviderTests
{
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();

    private readonly IOptions<TenancyOptions> _options = Options.Create(new TenancyOptions
    {
        Mode = "Isolated",
        Tenants = [new() { TenantId = First, ConnectionString = "first" }, new() { TenantId = Second, ConnectionString = "second" }]
    });

    private ITenantContext _current = null!;
    private TenantDataProtection _rings = null!;
    private IsolatedDataProtectionProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        var root = new InMemoryDatabaseRoot();
        _current = Substitute.For<ITenantContext>();
        _rings = new TenantDataProtection((o, connection) => o.UseInMemoryDatabase(connection, root));
        _provider = new IsolatedDataProtectionProvider(_options, _current, _rings);
    }

    [TearDown]
    public void TearDown() => _rings.Dispose();

    [Test]
    public void OneProtector_UsesTheKeysOfWhicheverTenantIsServed()
    {
        // The framework keeps a protector for the life of the host (the antiforgery one, for example).
        var protector = _provider.CreateProtector("cookie").CreateProtector("v2");

        _current.TenantId.Returns(First);
        var text = protector.Protect("hello");
        Assert.That(protector.Unprotect(text), Is.EqualTo("hello"));

        _current.TenantId.Returns(Second);
        Assert.That(() => protector.Unprotect(text), Throws.InstanceOf<CryptographicException>(), "another tenant's cookie");
        Assert.That(protector.Unprotect(protector.Protect("mine")), Is.EqualTo("mine"));
    }

    [Test]
    public async Task ItReadsWhatTheAdminHostProtectedForTheTenant()
    {
        var secret = (await _rings.GetAsync(Second, "second")).CreateProtector("settings").Protect("hunter2");
        _current.TenantId.Returns(Second);

        Assert.That(_provider.CreateProtector("settings").Unprotect(secret), Is.EqualTo("hunter2"));
    }

    [Test]
    public void WithoutAServedTenant_TheFirstOnesKeysAreUsed()
    {
        var protector = _provider.CreateProtector("p");
        _current.TenantId.Returns(First);
        var text = protector.Protect("hello");

        foreach (var tenant in new Guid?[] { null, TenantDefaults.DefaultTenantId })
        {
            _current.TenantId.Returns(tenant);
            Assert.That(protector.Unprotect(text), Is.EqualTo("hello"));
        }
    }

    [Test]
    public void NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new IsolatedDataProtectionProvider(null!, _current, _rings), Throws.ArgumentNullException);
            Assert.That(() => new IsolatedDataProtectionProvider(_options, null!, _rings), Throws.ArgumentNullException);
            Assert.That(() => new IsolatedDataProtectionProvider(_options, _current, null!), Throws.ArgumentNullException);
            Assert.That(() => _provider.CreateProtector(null!), Throws.ArgumentNullException);
            Assert.That(() => _provider.CreateProtector("p").CreateProtector(null!), Throws.ArgumentNullException);
        });
    }
}
