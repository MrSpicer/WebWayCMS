using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Models;

/// <summary>Shared limits for <see cref="ApiTokenDTO"/>.</summary>
public static class ApiTokenRules
{
    /// <summary>Every issued token starts with this, so a leaked one is recognizable in logs and scanners.</summary>
    public const string TokenPrefix = "wwc_";

    public const int MaxNameLength = 100;

    /// <summary>Shortest plaintext accepted from configuration (dev seed tokens).</summary>
    public const int MinSeedTokenLength = 32;

    /// <summary>Characters of the plaintext kept as <see cref="ApiTokenDTO.Prefix"/>.</summary>
    public const int DisplayPrefixLength = 12;

    /// <summary>The longest stored <see cref="ApiTokenDTO.Permissions"/> list.</summary>
    public const int MaxPermissionsLength = 4000;

    /// <summary>The permissions of a read-only token.</summary>
    public static IReadOnlyList<string> ReadOnlyPermissions { get; } = [ContentPermissions.View];

    /// <summary>
    /// Records that <paramref name="token"/> was revoked, when it is limited to permissions (a token with full access narrows
    /// nobody's rights, so its revocation is no access change).
    /// </summary>
    public static void RecordRevoked(IAccessChangeRecorder? changes, ApiTokenDTO token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (ParsePermissions(token.Permissions) is { } permissions)
            changes?.Record(AccessChange.TokenRevoked(token.Id, token.UserId, permissions));
    }

    /// <summary>The permissions a stored list names, or null for full access.</summary>
    public static IReadOnlyList<string>? ParsePermissions(string? stored)
        => stored?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// <paramref name="permissions"/> as stored: trimmed, without blanks or repeats, separated by spaces; null (full access) for
    /// null.
    /// </summary>
    public static string? FormatPermissions(IEnumerable<string>? permissions)
        => permissions == null
            ? null
            : string.Join(' ', permissions.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase));
}
