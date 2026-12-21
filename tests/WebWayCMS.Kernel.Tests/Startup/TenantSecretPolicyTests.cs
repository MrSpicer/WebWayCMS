using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class TenantSecretPolicyTests
{
    private static TenantSecretPolicy New(string environment, bool encrypted, bool inTheDatabase = true)
    {
        var host = Substitute.For<IHostEnvironment>();
        host.EnvironmentName.Returns(environment);
        return new TenantSecretPolicy(Options.Create(new KeyManagementOptions
        {
            XmlRepository = inTheDatabase
                ? new CmsKeyRepository(new ServiceCollection().BuildServiceProvider(), NullLoggerFactory.Instance)
                : Substitute.For<IXmlRepository>(),
            XmlEncryptor = encrypted ? Substitute.For<IXmlEncryptor>() : null
        }), host);
    }

    [Test]
    public void ClearTextKeysInTheDatabase_RefuseTenants_OutsideDevelopment()
    {
        Assert.Multiple(() =>
        {
            Assert.That(New("Production", encrypted: false).Refusal, Is.EqualTo(TenantSecretPolicy.RefusalMessage));
            Assert.That(() => New("Production", encrypted: false).ThrowIfRefused(), Throws.InvalidOperationException.With.Message.Contains("DataProtection:Certificates"));
            Assert.That(New("Production", encrypted: true).Refusal, Is.Null);
            Assert.That(() => New("Production", encrypted: true).ThrowIfRefused(), Throws.Nothing);
            Assert.That(New("Production", encrypted: false, inTheDatabase: false).Refusal, Is.Null, "a ring the host keeps elsewhere");
            Assert.That(New("Development", encrypted: false).Refusal, Is.Null);
            Assert.That(() => new TenantSecretPolicy(null!, Substitute.For<IHostEnvironment>()), Throws.ArgumentNullException);
            Assert.That(() => new TenantSecretPolicy(Options.Create(new KeyManagementOptions()), null!), Throws.ArgumentNullException);
        });
    }
}
