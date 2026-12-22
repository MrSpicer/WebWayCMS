using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The default <see cref="IApiTokenService"/>. Tokens are 32 random bytes (base64url) behind
/// <see cref="ApiTokenRules.TokenPrefix"/>; the table keeps only their SHA-256, which is enough for a
/// high-entropy secret (no slow hash needed) and makes validation one indexed lookup.
/// </summary>
public sealed class ApiTokenService : IApiTokenService
{
    /// <summary>A use is recorded only when the last one is older than this, so a busy agent doesn't write per call.</summary>
    internal static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(1);

    /// <summary>Why a seed token whose plaintext an Admin revoked is not brought back.</summary>
    public const string RevokedSeedTokenMessage =
        "That seed token was revoked and stays revoked. Remove it from configuration or configure a new token.";

    /// <summary>A limited token that names no permission.</summary>
    public const string NoPermissionMessage = "Choose at least one permission for the token.";

    /// <summary>A permission list that can't be stored.</summary>
    public const string BadPermissionsMessage = "The token's permissions are not valid.";

    private readonly AccountsDbContext _context;
    private readonly IAccessChangeRecorder? _changes;

    public ApiTokenService(AccountsDbContext context, IAccessChangeRecorder? changes = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _changes = changes;
    }

    public Task<(bool Success, string? ErrorMessage, string? PlainToken, ApiTokenDTO? Token)> CreateAsync(
        string userId, string name, DateTime? expiresUtc, CancellationToken ct = default)
        => CreateCoreAsync(userId, name, expiresUtc, null, null, ct);

    public Task<(bool Success, string? ErrorMessage, string? PlainToken, ApiTokenDTO? Token)> CreateAsync(
        string userId, string name, DateTime? expiresUtc, IReadOnlyCollection<Guid>? siteIds, CancellationToken ct = default)
        => CreateCoreAsync(userId, name, expiresUtc, siteIds, null, ct);

    public Task<(bool Success, string? ErrorMessage, string? PlainToken, ApiTokenDTO? Token)> CreateAsync(
        string userId, string name, DateTime? expiresUtc, IReadOnlyCollection<Guid>? siteIds, IReadOnlyCollection<string>? permissions,
        CancellationToken ct = default)
        => CreateCoreAsync(userId, name, expiresUtc, siteIds, permissions, ct);

    private async Task<(bool Success, string? ErrorMessage, string? PlainToken, ApiTokenDTO? Token)> CreateCoreAsync(
        string userId, string name, DateTime? expiresUtc, IReadOnlyCollection<Guid>? siteIds, IReadOnlyCollection<string>? permissions,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId)) return (false, "A user is required.", null, null);

        var stored = ApiTokenRules.FormatPermissions(permissions);
        if (stored != null)
        {
            if (stored.Length == 0) return (false, NoPermissionMessage, null, null);
            if (permissions!.Any(p => p.Trim().Any(char.IsWhiteSpace)) || stored.Length > ApiTokenRules.MaxPermissionsLength)
                return (false, BadPermissionsMessage, null, null);
        }

        var nameError = ValidateName(name);
        if (nameError != null) return (false, nameError, null, null);
        name = name.Trim();

        var now = DateTime.UtcNow;
        if (expiresUtc.HasValue && expiresUtc.Value <= now)
            return (false, "The expiry must be in the future.", null, null);

        var sameName = await LiveTokensNamedAsync(userId, name, ct);
        if (sameName.Any(t => !(t.ExpiresUtc <= now))) return (false, NameTakenMessage(name), null, null);

        // An expired token still holds its name in the unique index (its filter can't see the clock);
        // it can never be used again, so revoking it frees the name. Saved on its own: EF can't tell the
        // revoke releases a filtered index value, so it could otherwise order the insert first.
        if (sameName.Count > 0)
        {
            foreach (var expired in sameName) expired.RevokedUtc = now;
            await _context.SaveChangesAsync(ct);
        }

        var plain = ApiTokenRules.TokenPrefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var token = new ApiTokenDTO
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = name,
            TokenHash = Hash(plain),
            Prefix = DisplayPrefix(plain),
            CreatedUtc = now,
            ExpiresUtc = expiresUtc,
            Permissions = stored,
        };

        _context.Set<ApiTokenDTO>().Add(token);
        if (siteIds is { Count: > 0 })
        {
            foreach (var siteId in siteIds.Distinct())
                _context.Set<ApiTokenSiteDTO>().Add(new ApiTokenSiteDTO { TokenId = token.Id, SiteId = siteId });
        }
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent create (e.g. a double-submitted form) took the name between the check and the insert.
            _context.ChangeTracker.Clear();
            return (false, NameTakenMessage(name), null, null);
        }

        if (ApiTokenRules.ParsePermissions(stored) is { } limit)
            _changes?.Record(AccessChange.TokenCreated(token.Id, userId, limit));
        return (true, null, plain, token);
    }

    public async Task<ApiTokenDTO?> ValidateAsync(string? plainToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(plainToken)) return null;

        var hash = Hash(plainToken);
        var token = await _context.Set<ApiTokenDTO>().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        var now = DateTime.UtcNow;
        if (token == null || token.RevokedUtc.HasValue || token.ExpiresUtc <= now) return null;

        if (token.LastUsedUtc == null || now - token.LastUsedUtc.Value >= LastUsedResolution)
        {
            token.LastUsedUtc = now;
            await _context.SaveChangesAsync(ct);
        }

        return token;
    }

    public async Task<IReadOnlyList<Guid>> GetSiteIdsAsync(Guid tokenId, CancellationToken ct = default)
        => await _context.Set<ApiTokenSiteDTO>().AsNoTracking()
            .Where(s => s.TokenId == tokenId).Select(s => s.SiteId).ToListAsync(ct);

    public async Task<(bool Success, string? ErrorMessage)> SetSitesAsync(
        Guid tokenId, string actingUserId, bool actingIsAdmin, IReadOnlyCollection<Guid>? siteIds, CancellationToken ct = default)
    {
        var token = await _context.Set<ApiTokenDTO>().FirstOrDefaultAsync(t => t.Id == tokenId, ct);
        if (token == null || (!actingIsAdmin && token.UserId != actingUserId))
            return (false, "Token not found.");
        var existing = await _context.Set<ApiTokenSiteDTO>().Where(s => s.TokenId == tokenId).ToListAsync(ct);
        _context.Set<ApiTokenSiteDTO>().RemoveRange(existing);
        foreach (var siteId in (siteIds ?? []).Distinct())
            _context.Set<ApiTokenSiteDTO>().Add(new ApiTokenSiteDTO { TokenId = tokenId, SiteId = siteId });
        await _context.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task<bool> IsAllowedOnSiteAsync(Guid tokenId, Guid? siteId, CancellationToken ct = default)
    {
        var sites = await _context.Set<ApiTokenSiteDTO>().AsNoTracking()
            .Where(s => s.TokenId == tokenId).Select(s => s.SiteId).ToListAsync(ct);
        return sites.Count == 0 || (siteId is { } id && sites.Contains(id));
    }

    public async Task<IReadOnlyList<ApiTokenDTO>> ListForUserAsync(string userId, CancellationToken ct = default)
    {
        return await _context.Set<ApiTokenDTO>()
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.CreatedUtc)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ApiTokenListItem>> ListAllAsync(CancellationToken ct = default)
    {
        var rows = await (
                from t in _context.Set<ApiTokenDTO>().AsNoTracking()
                join u in _context.Set<IdentityUser>().AsNoTracking() on t.UserId equals u.Id into users
                from u in users.DefaultIfEmpty()
                orderby t.CreatedUtc descending
                select new { Token = t, Email = u == null ? null : u.Email })
            .ToListAsync(ct);

        var sites = (await _context.Set<ApiTokenSiteDTO>().AsNoTracking().ToListAsync(ct)).ToLookup(s => s.TokenId, s => s.SiteId);
        return rows.Select(r => new ApiTokenListItem(r.Token, r.Email) { SiteIds = sites[r.Token.Id].ToList() }).ToList();
    }

    public async Task<(bool Success, string? ErrorMessage)> RevokeAsync(
        Guid tokenId, string actingUserId, bool actingIsAdmin, CancellationToken ct = default)
    {
        var token = await _context.Set<ApiTokenDTO>().FirstOrDefaultAsync(t => t.Id == tokenId, ct);
        // An owner check that fails reads the same as a missing token, so ids of other users' tokens don't leak.
        if (token == null || (!actingIsAdmin && token.UserId != actingUserId))
            return (false, "Token not found.");

        if (!token.RevokedUtc.HasValue)
        {
            token.RevokedUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
            ApiTokenRules.RecordRevoked(_changes, token);
        }

        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> UpsertSeedTokenAsync(
        string userId, string name, string plainToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return (false, "A user is required.");

        var nameError = ValidateName(name);
        if (nameError != null) return (false, nameError);
        name = name.Trim();

        if (string.IsNullOrWhiteSpace(plainToken) || plainToken.Length < ApiTokenRules.MinSeedTokenLength)
            return (false, $"A seed token must be at least {ApiTokenRules.MinSeedTokenLength} characters.");

        var hash = Hash(plainToken);
        // The plaintext's own row comes first: a seed entry renamed in config keeps its token (inserting
        // a second row with the same hash would break the unique TokenHash index and fail the boot).
        var existing = await _context.Set<ApiTokenDTO>().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (existing != null && existing.UserId != userId)
            return (false, "That seed token is already issued to another user.");

        // A revocation is final: a boot never revives a token an Admin revoked. Configure a new token instead.
        if (existing?.RevokedUtc != null)
            return (false, RevokedSeedTokenMessage);

        // Otherwise the newest live token of that name is repointed; revoked ones of the name are left alone.
        existing ??= await _context.Set<ApiTokenDTO>()
            .Where(t => t.UserId == userId && t.Name == name && t.RevokedUtc == null)
            .OrderByDescending(t => t.CreatedUtc)
            .FirstOrDefaultAsync(ct);

        if (existing != null && existing.Name != name)
        {
            // The row is about to hold the name live: retire any other live token holding it first, in its
            // own save, so the (UserId, Name) unique index never sees both.
            var holders = (await LiveTokensNamedAsync(userId, name, ct)).Where(t => t.Id != existing.Id).ToList();
            if (holders.Count > 0)
            {
                foreach (var holder in holders) holder.RevokedUtc = DateTime.UtcNow;
                await _context.SaveChangesAsync(ct);
                foreach (var holder in holders) ApiTokenRules.RecordRevoked(_changes, holder);
            }
        }

        if (existing == null)
        {
            _context.Set<ApiTokenDTO>().Add(new ApiTokenDTO
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Name = name,
                TokenHash = hash,
                Prefix = DisplayPrefix(plainToken),
                CreatedUtc = DateTime.UtcNow,
            });
        }
        else if (existing.Name != name || existing.TokenHash != hash || existing.ExpiresUtc.HasValue)
        {
            existing.Name = name;
            existing.TokenHash = hash;
            existing.Prefix = DisplayPrefix(plainToken);
            existing.ExpiresUtc = null;
        }
        else
        {
            return (true, null);
        }

        await _context.SaveChangesAsync(ct);
        return (true, null);
    }

    /// <summary>Lowercase hex SHA-256 of the token's UTF-8 bytes.</summary>
    internal static string Hash(string plainToken) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plainToken)));

    // Every stored token is longer than the prefix (issued ones by construction, seeded ones by MinSeedTokenLength).
    private static string DisplayPrefix(string plainToken) => plainToken[..ApiTokenRules.DisplayPrefixLength];

    private static string? ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "A token name is required.";
        if (name.Trim().Length > ApiTokenRules.MaxNameLength)
            return $"A token name can be at most {ApiTokenRules.MaxNameLength} characters.";
        return null;
    }

    private static string NameTakenMessage(string name) => $"You already have a token named '{name}'.";

    /// <summary>The user's unrevoked tokens named <paramref name="name"/> (expired ones included), tracked.</summary>
    private Task<List<ApiTokenDTO>> LiveTokensNamedAsync(string userId, string name, CancellationToken ct) =>
        _context.Set<ApiTokenDTO>().Where(t => t.UserId == userId && t.Name == name && t.RevokedUtc == null).ToListAsync(ct);
}
