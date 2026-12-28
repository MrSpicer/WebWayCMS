using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Issues, validates and revokes personal access tokens. Only token hashes are stored.
/// </summary>
public interface IApiTokenService
{
    /// <summary>
    /// Issues a new token for <paramref name="userId"/>. The plaintext is returned once and never stored.
    /// A name is unique among the user's unexpired, unrevoked tokens; an expired token of the same name is
    /// revoked to free it.
    /// </summary>
    Task<(bool Success, string? ErrorMessage, string? PlainToken, ApiTokenDTO? Token)> CreateAsync(
        string userId, string name, DateTime? expiresUtc, CancellationToken ct = default);

    /// <summary>Issues a token optionally restricted to listed sites (empty/null means every site its user can use).</summary>
    Task<(bool Success, string? ErrorMessage, string? PlainToken, ApiTokenDTO? Token)> CreateAsync(
        string userId, string name, DateTime? expiresUtc, IReadOnlyCollection<Guid>? siteIds, CancellationToken ct = default);

    /// <summary>
    /// Issues a token optionally restricted to listed sites, and limited to <paramref name="permissions"/> (null is full access:
    /// everything its user may do; a token always may use what it exists for, <see cref="WebWayCMS.Accounts.Tokens.ApiTokenUse"/>). A list with no permission, a key holding a space or a
    /// list longer than <see cref="ApiTokenRules.MaxPermissionsLength"/> is refused.
    /// </summary>
    Task<(bool Success, string? ErrorMessage, string? PlainToken, ApiTokenDTO? Token)> CreateAsync(
        string userId, string name, DateTime? expiresUtc, IReadOnlyCollection<Guid>? siteIds, IReadOnlyCollection<string>? permissions,
        CancellationToken ct = default);

    /// <summary>
    /// The token row for <paramref name="plainToken"/> when it is known, not revoked and not expired;
    /// otherwise null. Records the use (at most once per minute).
    /// </summary>
    Task<ApiTokenDTO?> ValidateAsync(string? plainToken, CancellationToken ct = default);

    /// <summary>The user's tokens, newest first.</summary>
    Task<IReadOnlyList<ApiTokenDTO>> ListForUserAsync(string userId, CancellationToken ct = default);

    /// <summary>Every user's tokens with the owner's email, newest first.</summary>
    Task<IReadOnlyList<ApiTokenListItem>> ListAllAsync(CancellationToken ct = default);

    /// <summary>The site ids a token is restricted to; empty means unrestricted.</summary>
    Task<IReadOnlyList<Guid>> GetSiteIdsAsync(Guid tokenId, CancellationToken ct = default);

    /// <summary>Replaces a token's site restriction (empty clears it).</summary>
    Task<(bool Success, string? ErrorMessage)> SetSitesAsync(
        Guid tokenId, string actingUserId, bool actingIsAdmin, IReadOnlyCollection<Guid>? siteIds, CancellationToken ct = default);

    /// <summary>Whether a token may be used on <paramref name="siteId"/>: true when unrestricted or the site is listed.</summary>
    Task<bool> IsAllowedOnSiteAsync(Guid tokenId, Guid? siteId, CancellationToken ct = default);

    /// <summary>
    /// Revokes a token. The owner may revoke their own; <paramref name="actingIsAdmin"/> may revoke any.
    /// Revoking an already-revoked token succeeds without changing it.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> RevokeAsync(
        Guid tokenId, string actingUserId, bool actingIsAdmin, CancellationToken ct = default);

    /// <summary>
    /// Makes <paramref name="plainToken"/> a live token named <paramref name="name"/> for the user
    /// (development seeding). Idempotent: the row already holding that plaintext is renamed (refused when it
    /// belongs to another user, or when it was revoked: a revocation is never undone by a boot); otherwise the
    /// newest live token of that name is re-pointed at the plaintext, or a new token is created. Any other live
    /// token holding the name is revoked.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> UpsertSeedTokenAsync(
        string userId, string name, string plainToken, CancellationToken ct = default);
}
