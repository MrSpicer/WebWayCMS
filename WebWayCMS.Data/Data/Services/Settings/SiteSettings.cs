using System.Security.Cryptography;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Settings;

/// <inheritdoc cref="ISiteSettings"/>
public sealed class SiteSettings : ISiteSettings
{
    public const string ProtectorPurpose = "WebWayCMS.SiteSettings";
    public const string KeyNotAllowedMessage = "That setting is not allowed for a site.";

    private readonly DbContext? _catalog;
    private readonly IConfiguration? _configuration;
    private readonly ITenantContext? _tenantContext;
    private readonly ISiteContext? _siteContext;
    private readonly IDataProtector? _protector;
    private readonly Tenancy.ITenantMirror? _mirror;
    private readonly SiteSettingCache? _cache;
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object> _bound = new(StringComparer.Ordinal);
    private IReadOnlyList<SiteSettingDTO>? _rows;

    public SiteSettings(
        DbContext? catalog,
        IConfiguration? configuration = null,
        ITenantContext? tenantContext = null,
        ISiteContext? siteContext = null,
        IDataProtectionProvider? dataProtection = null,
        Tenancy.ITenantMirror? mirror = null,
        SiteSettingCache? cache = null)
    {
        _catalog = catalog;
        _configuration = configuration;
        _tenantContext = tenantContext;
        _siteContext = siteContext;
        _protector = dataProtection?.CreateProtector(ProtectorPurpose);
        _mirror = mirror;
        _cache = cache;
    }

    public string? Get(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (_values.TryGetValue(key, out var cached))
            return cached;
        var tenant = CurrentTenant();
        var site = CurrentSite();
        // A site's value wins over its tenant's (as in Bind), whatever order the rows come in.
        var row = Rows().OrderBy(r => r.Scope).LastOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase)
            && (r.Scope == SiteSettingScope.Tenant && r.ScopeId == tenant
                || site != null && r.Scope == SiteSettingScope.Site && r.ScopeId == site));
        var value = row != null ? Unprotect(row) : _configuration?[key];
        _values[key] = value;
        return value;
    }

    public TOptions Bind<TOptions>(string sectionName) where TOptions : class, new()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sectionName);
        if (_bound.TryGetValue(sectionName, out var cached))
            return (TOptions)cached;

        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (_configuration != null)
        {
            foreach (var pair in _configuration.AsEnumerable())
                if (pair.Value != null && pair.Key.StartsWith(sectionName + ":", StringComparison.OrdinalIgnoreCase))
                    values[pair.Key] = pair.Value;
        }
        var tenant = CurrentTenant();
        var site = CurrentSite();
        foreach (var row in Rows()
                     .Where(r => r.Key.StartsWith(sectionName + ":", StringComparison.OrdinalIgnoreCase)
                         && (r.Scope == SiteSettingScope.Tenant && r.ScopeId == tenant
                             || site != null && r.Scope == SiteSettingScope.Site && r.ScopeId == site))
                     .OrderBy(r => r.Scope))
        {
            var value = Unprotect(row);
            if (value != null)
                values[row.Key] = value;
        }
        var built = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var result = built.GetSection(sectionName).Get<TOptions>() ?? new TOptions();
        _bound[sectionName] = result;
        return result;
    }

    public async Task<(bool Success, string? ErrorMessage)> SetAsync(
        SiteSettingScope scope, Guid scopeId, string key, string value, bool isSecret, CancellationToken ct = default)
    {
        if (!SiteSettingKeys.IsAllowed(key))
            return (false, KeyNotAllowedMessage);
        // A key that is always a secret is protected whether or not the caller says so.
        isSecret |= SiteSettingKeys.IsSecretKey(key.Trim());
        if (isSecret && _protector == null)
            return (false, "Data Protection is not configured for secret settings.");

        var stored = isSecret ? _protector!.Protect(value ?? string.Empty) : value ?? string.Empty;
        var catalog = _catalog ?? throw new InvalidOperationException("No database context is available for settings.");
        var existing = await catalog.Set<SiteSettingDTO>()
            .FirstOrDefaultAsync(s => s.Scope == scope && s.ScopeId == scopeId && s.Key == key, ct);
        if (existing == null)
        {
            catalog.Set<SiteSettingDTO>().Add(new SiteSettingDTO
            {
                Id = Guid.NewGuid(),
                Scope = scope,
                ScopeId = scopeId,
                Key = key.Trim(),
                Value = stored,
                IsSecret = isSecret
            });
        }
        else
        {
            existing.Value = stored;
            existing.IsSecret = isSecret;
            existing.Key = key.Trim();
        }
        await catalog.SaveChangesAsync(ct);
        _cache?.Invalidate();
        _rows = null;
        _values.Clear();
        _bound.Clear();
        if (_mirror != null)
        {
            Guid? tenant = scope == SiteSettingScope.Tenant ? scopeId : null;
            if (scope == SiteSettingScope.Site)
                tenant = await catalog.Set<SiteDTO>().Where(s => s.Id == scopeId).Select(s => (Guid?)s.TenantId).FirstOrDefaultAsync(ct);
            if (tenant is { } tid && tid != TenantDefaults.DefaultTenantId)
                await _mirror.TryMirrorAsync(tid, ct);
        }
        return (true, null);
    }

    public async Task<IReadOnlyList<SiteSettingView>> ListAsync(
        SiteSettingScope scope, Guid scopeId, CancellationToken ct = default)
    {
        var stored = _catalog == null
            ? new Dictionary<string, SiteSettingDTO>(StringComparer.OrdinalIgnoreCase)
            : await _catalog.Set<SiteSettingDTO>().AsNoTracking()
                .Where(s => s.Scope == scope && s.ScopeId == scopeId)
                .ToDictionaryAsync(s => s.Key, StringComparer.OrdinalIgnoreCase, ct);
        var keys = SiteSettingKeys.KnownKeys.Concat(stored.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
        return keys.Select(key =>
        {
            if (!stored.TryGetValue(key, out var row))
                return new SiteSettingView(key, null, SiteSettingKeys.IsSecretKey(key), false);
            var secret = row.IsSecret || SiteSettingKeys.IsSecretKey(key);
            return new SiteSettingView(key, secret ? null : row.Value, secret, true);
        }).ToList();
    }

    /// <summary>The stored settings of the current site and its tenant, read once per request.</summary>
    private IReadOnlyList<SiteSettingDTO> Rows()
    {
        if (_rows != null)
            return _rows;
        if (_catalog == null)
            return _rows = [];
        var tenant = CurrentTenant();
        var site = CurrentSite();
        try
        {
            return _rows = _cache?.Get(tenant, site, Load) ?? Load();
        }
        catch (Exception ex)
        {
            throw new SiteSettingsUnavailableException(ex);
        }

        IReadOnlyList<SiteSettingDTO> Load() => _catalog.Set<SiteSettingDTO>().AsNoTracking()
            .Where(r => r.Scope == SiteSettingScope.Tenant && r.ScopeId == tenant
                || site != null && r.Scope == SiteSettingScope.Site && r.ScopeId == site)
            .ToList();
    }

    private Guid CurrentTenant() => _tenantContext?.TenantId ?? TenantDefaults.DefaultTenantId;

    private Guid? CurrentSite()
    {
        try
        {
            return _siteContext?.SiteId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private string? Unprotect(SiteSettingDTO row)
    {
        if (!row.IsSecret)
            return row.Value;
        if (_protector == null)
            return null;
        try
        {
            return _protector.Unprotect(row.Value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
