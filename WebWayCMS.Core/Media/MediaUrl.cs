using WebWayCMS.Security;

namespace WebWayCMS.Media;

/// <summary>
/// Builds the public URL for a stored media blob.
/// </summary>
/// <remarks>
/// The URL carries the content hash as its identity and the original file name only as a readable,
/// sanitized tail. Because the address is the content hash, the bytes it names can never change,
/// which is what lets the serving endpoint mark responses immutable.
/// </remarks>
public static class MediaUrl
{
    /// <summary>The fixed path prefix the media endpoint is served from.</summary>
    public const string BasePath = "/media";

    internal const string FallbackFileName = "image";

    /// <summary>
    /// Returns the public URL for a blob, or an empty string when the hash is missing.
    /// </summary>
    /// <remarks>
    /// When <paramref name="contentType"/> is a known image type, the file name is given that type's
    /// extension unless it already ends in one. CDNs such as Cloudflare decide by extension alone
    /// whether a path is a cacheable static file, so an extensionless tail (an upload named
    /// <c>photo</c>, or the <see cref="FallbackFileName"/>) would send every request to the origin.
    /// </remarks>
    public static string For(string? hash, string? originalFileName = null, string? contentType = null)
    {
        if (string.IsNullOrWhiteSpace(hash))
            return string.Empty;

        var name = WithExtension(SafeFileName(originalFileName), contentType);
        return $"{BasePath}/{hash}/{name}";
    }

    /// <summary>
    /// Appends the canonical extension for <paramref name="contentType"/> unless
    /// <paramref name="fileName"/> already ends in one of that type's extensions (case-insensitive).
    /// An unknown or missing content type leaves the name unchanged.
    /// </summary>
    internal static string WithExtension(string fileName, string? contentType)
    {
        var extensions = ExtensionsFor(contentType);
        if (extensions.Length == 0)
            return fileName;

        foreach (var extension in extensions)
        {
            if (fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                return fileName;
        }

        return fileName + extensions[0];
    }

    /// <summary>The extensions for a sniffed image content type, canonical first; empty when unknown.</summary>
    private static string[] ExtensionsFor(string? contentType) =>
        contentType?.Trim().ToLowerInvariant() switch
        {
            ImageValidator.PngContentType => [".png"],
            ImageValidator.JpegContentType => [".jpg", ".jpeg"],
            ImageValidator.GifContentType => [".gif"],
            ImageValidator.WebpContentType => [".webp"],
            _ => [],
        };

    /// <summary>
    /// Reduces a stored file name to a conservative set of URL-safe characters. The result is
    /// cosmetic — the hash segment alone identifies the blob — so anything unexpected is dropped
    /// rather than escaped.
    /// </summary>
    internal static string SafeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return FallbackFileName;

        var trimmed = fileName.Trim();
        var lastSlash = trimmed.LastIndexOfAny(['/', '\\']);
        if (lastSlash >= 0)
            trimmed = trimmed[(lastSlash + 1)..];

        var buffer = new System.Text.StringBuilder(trimmed.Length);
        foreach (var c in trimmed)
        {
            if (char.IsAsciiLetterOrDigit(c) || c == '.' || c == '-' || c == '_')
                buffer.Append(c);
            else if (c == ' ')
                buffer.Append('-');
        }

        var result = buffer.ToString().Trim('.', '-');
        return result.Length == 0 ? FallbackFileName : result;
    }
}
