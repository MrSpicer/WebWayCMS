using System.Xml.Linq;

using Microsoft.AspNetCore.DataProtection.XmlEncryption;

namespace WebWayCMS.Startup;

/// <summary>
/// Encrypts the secrets of a Data Protection key that was stored before the ring had an encryptor, in the form the
/// framework stores and reads encrypted keys. The framework itself encrypts only the keys it creates.
/// </summary>
internal static class StoredKeyProtector
{
    private static readonly XNamespace Ns = "http://schemas.asp.net/2015/03/dataProtection";

    /// <summary><paramref name="xml"/> with its secrets encrypted, or null when none is in clear text.</summary>
    internal static string? Protect(string xml, IXmlEncryptor encryptor)
    {
        var key = XElement.Parse(xml);
        var secrets = key.Descendants().Where(e => (bool?)e.Attribute(Ns + "requiresEncryption") == true).ToList();
        if (secrets.Count == 0)
            return null;

        foreach (var secret in secrets)
        {
            // Its comments warn that the key is in clear text.
            secret.DescendantNodes().OfType<XComment>().Remove();
            var encrypted = encryptor.Encrypt(new XElement(secret));
            secret.ReplaceWith(new XElement(Ns + "encryptedSecret",
                new XAttribute("decryptorType", encrypted.DecryptorType.AssemblyQualifiedName!), encrypted.EncryptedElement));
        }
        return key.ToString(SaveOptions.DisableFormatting);
    }
}
