namespace WebWayCMS;

/// <summary>
/// ASP.NET Core Data Protection settings, bound from the "DataProtection" configuration section and applied by
/// <c>CmsDataProtectionRegistration</c> in both deployment modes. By default the key ring lives in the CMS database
/// (<c>DataProtectionKeys</c>) under one application name, so every host on that database (admin and
/// rendering-only, any number of instances) protects and unprotects with the same keys: auth cookies, antiforgery
/// tokens and emailed account links (invitation, password reset, email confirmation) survive a redeploy and are
/// valid on every host. The keys are stored unencrypted, like the framework's file-system default on Linux, unless
/// <see cref="Certificates"/> names one or the host calls <c>AddDataProtection().ProtectKeysWith…()</c> itself. A host with
/// tenants must do either (outside development): these keys protect the tenants' connection strings in the same database.
/// </summary>
public sealed class CmsDataProtectionOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "DataProtection";

    /// <summary>The default <see cref="ApplicationName"/>.</summary>
    public const string DefaultApplicationName = "WebWayCMS";

    /// <summary>
    /// The Data Protection application discriminator. Hosts that share cookies and tokens must use the same name
    /// (and the same key ring); two sites on one database that must not trust each other's cookies use different
    /// names. Defaults to <see cref="DefaultApplicationName"/>; must not be empty.
    /// </summary>
    public string ApplicationName { get; set; } = DefaultApplicationName;

    /// <summary>
    /// When true (the default), the key ring is persisted to the CMS database. When false, the CMS configures
    /// nothing, and the framework default (a per-machine key directory) applies unless the host configures its
    /// own key storage.
    /// </summary>
    public bool PersistToDatabase { get; set; } = true;

    /// <summary>
    /// The certificates (with their private keys) that encrypt the keys in the database: the first encrypts, each of them
    /// decrypts, so a new one is put first and the old one kept until no key uses it. Every host on the database needs
    /// them all. Empty: the keys are stored unencrypted.
    /// </summary>
    public List<CmsKeyCertificateOptions> Certificates { get; set; } = [];

    /// <summary>Whether <see cref="ApplicationName"/> is set and every certificate names a file.</summary>
    public bool IsValid() => !string.IsNullOrWhiteSpace(ApplicationName) && Certificates.TrueForAll(c => !string.IsNullOrWhiteSpace(c.Path));
}
