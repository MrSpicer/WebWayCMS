namespace WebWayCMS;

/// <summary>
/// ASP.NET Core Data Protection settings, bound from the "DataProtection" configuration section and applied by
/// <c>CmsDataProtectionRegistration</c> in both deployment modes. By default the key ring lives in the CMS database
/// (<c>DataProtectionKeys</c>) under one application name, so every host on that database (admin and
/// rendering-only, any number of instances) protects and unprotects with the same keys: auth cookies, antiforgery
/// tokens and emailed account links (invitation, password reset, email confirmation) survive a redeploy and are
/// valid on every host. The keys are stored unencrypted, like the framework's file-system default on Linux; a
/// host that wants them encrypted at rest calls <c>AddDataProtection().ProtectKeysWith…()</c> itself.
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

    /// <summary>Whether <see cref="ApplicationName"/> is set.</summary>
    public bool IsValid() => !string.IsNullOrWhiteSpace(ApplicationName);
}
