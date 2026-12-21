using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>With the framework's own key manager: what is encrypted here, it must be able to read.</summary>
[TestFixture]
public class StoredKeyProtectorTests
{
    private sealed class MemoryRepository(List<XElement> keys) : IXmlRepository
    {
        public IReadOnlyCollection<XElement> GetAllElements() => keys.ToList();

        public void StoreElement(XElement element, string friendlyName) => keys.Add(element);
    }

    private static ServiceProvider Ring(List<XElement> keys, X509Certificate2? certificate)
    {
        var services = new ServiceCollection();
        var ring = services.AddDataProtection().SetApplicationName("t");
        services.Configure<KeyManagementOptions>(o => o.XmlRepository = new MemoryRepository(keys));
        if (certificate != null)
            ring.ProtectKeysWithCertificate(certificate).UnprotectKeysWithAnyCertificate(certificate);
        return services.BuildServiceProvider();
    }

    [Test]
    public void AClearTextKey_IsEncrypted_AndStillReadsWhatItProtected()
    {
        using var rsa = RSA.Create(2048);
        using var certificate = new CertificateRequest("CN=t", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var keys = new List<XElement>();
        using var before = Ring(keys, null);
        var secret = before.GetRequiredService<IDataProtectionProvider>().CreateProtector("p").Protect("hunter2");
        var clear = keys.Single().ToString();
        var masterKey = keys.Single().Descendants("value").Single().Value;
        using var after = Ring(keys, certificate);
        var encryptor = after.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlEncryptor!;

        var encrypted = StoredKeyProtector.Protect(clear, encryptor)!;
        keys[0] = XElement.Parse(encrypted);

        Assert.Multiple(() =>
        {
            Assert.That(clear, Does.Contain(masterKey));
            Assert.That(encrypted, Does.Not.Contain(masterKey).And.Not.Contain("unencrypted form"));
            Assert.That(after.GetRequiredService<IDataProtectionProvider>().CreateProtector("p").Unprotect(secret), Is.EqualTo("hunter2"));
            Assert.That(StoredKeyProtector.Protect(encrypted, encryptor), Is.Null, "already encrypted");
            Assert.That(StoredKeyProtector.Protect("<revocation version=\"1\" />", encryptor), Is.Null);
        });
    }
}
