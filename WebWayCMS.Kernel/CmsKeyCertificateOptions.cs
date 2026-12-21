namespace WebWayCMS;

/// <summary>One certificate of <see cref="CmsDataProtectionOptions.Certificates"/>.</summary>
public sealed class CmsKeyCertificateOptions
{
    /// <summary>The path of a PKCS #12 (.pfx) file holding the certificate and its RSA private key.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>The file's password, if it has one.</summary>
    public string? Password { get; set; }
}
