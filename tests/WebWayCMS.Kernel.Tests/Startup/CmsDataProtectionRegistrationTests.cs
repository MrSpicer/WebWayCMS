using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsDataProtectionRegistrationTests
{
    private static ServiceProvider Build(params (string Key, string? Value)[] settings)
    {
        var values = new Dictionary<string, string?>
        {
            { "ConnectionStrings:DefaultConnection", "Host=localhost;Database=test;Username=test;Password=test" }
        };
        foreach (var (key, value) in settings)
            values[key] = value;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = WebApplication.CreateBuilder().Services;
        services.AddWebWayCmsRendering(config);
        return services.BuildServiceProvider();
    }

    [Test]
    public void Default_PersistsKeysToTheCmsDatabaseUnderTheCmsName()
    {
        using var sp = Build();

        Assert.Multiple(() =>
        {
            Assert.That(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository,
                Is.InstanceOf<EntityFrameworkCoreXmlRepository<CmsDbContext>>());
            Assert.That(sp.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator,
                Is.EqualTo(CmsDataProtectionOptions.DefaultApplicationName));
        });
    }

    [Test]
    public void ConfiguredApplicationName_IsTheDiscriminator()
    {
        using var sp = Build(("DataProtection:ApplicationName", "my-site"));

        Assert.That(sp.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator,
            Is.EqualTo("my-site"));
    }

    [Test]
    public void IsolatedHost_ProtectsWithTheKeysOfTheTenantItServes()
    {
        (string, string?)[] isolated =
        [
            ("Tenancy:Mode", "Isolated"),
            ("Tenancy:Tenants:0:TenantId", Guid.NewGuid().ToString()), ("Tenancy:Tenants:0:ConnectionString", "Host=localhost;Database=a"),
            ("Tenancy:Tenants:1:TenantId", Guid.NewGuid().ToString()), ("Tenancy:Tenants:1:ConnectionString", "Host=localhost;Database=b"),
        ];
        using var sp = Build(isolated);
        using var ownKeys = Build([.. isolated, ("DataProtection:PersistToDatabase", "false")]);

        Assert.Multiple(() =>
        {
            Assert.That(sp.GetRequiredService<IDataProtectionProvider>(), Is.InstanceOf<IsolatedDataProtectionProvider>());
            Assert.That(ownKeys.GetRequiredService<IDataProtectionProvider>(), Is.Not.InstanceOf<IsolatedDataProtectionProvider>());
        });
    }

    [Test]
    public void PersistToDatabaseFalse_LeavesTheFrameworkDefault()
    {
        using var sp = Build(("DataProtection:PersistToDatabase", "false"));

        Assert.That(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository,
            Is.Not.InstanceOf<EntityFrameworkCoreXmlRepository<CmsDbContext>>());
    }

    [Test]
    public void EmptyApplicationName_FailsValidationAndConfiguresNothing()
    {
        using var sp = Build(("DataProtection:ApplicationName", " "));

        Assert.Multiple(() =>
        {
            Assert.That(() => sp.GetRequiredService<IOptions<CmsDataProtectionOptions>>().Value,
                Throws.InstanceOf<OptionsValidationException>());
            Assert.That(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository,
                Is.Not.InstanceOf<EntityFrameworkCoreXmlRepository<CmsDbContext>>());
        });
    }

    private static string CreateCertificate(string password)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=webwaycms-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{Guid.NewGuid():N}.pfx");
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pkcs12, password));
        return path;
    }

    [Test]
    public void Certificates_TheFirstEncryptsTheKeys()
    {
        var (current, old) = (CreateCertificate("one"), CreateCertificate("two"));
        try
        {
            using var sp = Build(
                ("DataProtection:Certificates:0:Path", current), ("DataProtection:Certificates:0:Password", "one"),
                ("DataProtection:Certificates:1:Path", old), ("DataProtection:Certificates:1:Password", "two"));

            Assert.That(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlEncryptor, Is.InstanceOf<CertificateXmlEncryptor>());
        }
        finally
        {
            File.Delete(current);
            File.Delete(old);
        }
    }

    [Test]
    public void ACertificateWithoutAPath_FailsValidation()
    {
        using var sp = Build(("DataProtection:Certificates:0:Password", "one"));

        Assert.That(() => sp.GetRequiredService<IOptions<CmsDataProtectionOptions>>().Value, Throws.InstanceOf<OptionsValidationException>());
    }
}
