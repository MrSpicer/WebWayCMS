using System.Collections.Concurrent;

namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// The tenants whose database just refused log entries (a singleton): <see cref="EfLogEntryStore"/> leaves such a database
/// alone for <see cref="RetryAfter"/>, so one that doesn't answer can't hold up the entries of every other tenant.
/// </summary>
public sealed class TenantLogOutages
{
    /// <summary>How long a database that failed is not tried again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _retryAt = new();
    private readonly TimeProvider _time;

    public TenantLogOutages(TimeProvider? time = null) => _time = time ?? TimeProvider.System;

    /// <summary>Whether the tenant's database failed less than <see cref="RetryAfter"/> ago.</summary>
    public bool IsDown(Guid tenantId) => _retryAt.TryGetValue(tenantId, out var retryAt) && _time.GetUtcNow() < retryAt;

    /// <summary>Records that the tenant's database failed.</summary>
    public void Report(Guid tenantId) => _retryAt[tenantId] = _time.GetUtcNow() + RetryAfter;
}
