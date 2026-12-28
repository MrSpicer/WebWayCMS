using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.EntityConfiguration;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// Keeps log entries in the <c>LogEntries</c> table through EF Core. Only portable LINQ is used
/// (no provider-specific functions or column types), so it works on whichever provider the context runs on.
/// Bounded columns are truncated rather than failing the batch.
/// <para>
/// A tenant's entries go to the tenant's own database, the others (no tenant, or the default one) to the main database,
/// which also takes the entries of a tenant whose database can't be written. On a tenant's site a read merges the tenant's
/// database with what the main one holds of that tenant and of the host itself; the ids of rows in the tenant's own
/// database are negative there, so an id names one row of the two. <see cref="DeleteBeforeAsync"/> works on the current
/// tenant's database only.
/// </para>
/// </summary>
public sealed class EfLogEntryStore : ILogEntryStore
{
    internal const int DeleteBatchSize = 1000;

    private readonly LoggingDbContext _context;
    private readonly IServiceScopeFactory? _scopes;
    private readonly ITenantContext? _tenant;
    private readonly ISiteRegistry? _sites;
    private readonly TenantLogOutages _outages;

    /// <param name="context">The current tenant's database.</param>
    /// <param name="scopes">Opens another tenant's database; null: everything is in <paramref name="context"/>'s.</param>
    /// <param name="tenant">The current tenant; null: the default one.</param>
    /// <param name="sites">Names the active tenants, the only ones whose database is opened for writing.</param>
    /// <param name="outages">Remembers the tenant databases that just failed.</param>
    public EfLogEntryStore(LoggingDbContext context, IServiceScopeFactory? scopes = null, ITenantContext? tenant = null,
        ISiteRegistry? sites = null, TenantLogOutages? outages = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _scopes = scopes;
        _tenant = tenant;
        _sites = sites;
        _outages = outages ?? new TenantLogOutages();
    }

    /// <summary>The current tenant when it has a database beside the main one, else null.</summary>
    private Guid? OwnDatabaseTenant => _scopes != null && _tenant is { IsDefault: false } tenant ? tenant.TenantId : null;

    public async Task WriteAsync(IReadOnlyList<CmsLogEntry> entries, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
            return;

        var main = new List<CmsLogEntry>();
        foreach (var group in entries.GroupBy(e => e.TenantId ?? TenantDefaults.DefaultTenantId))
        {
            if (group.Key == TenantDefaults.DefaultTenantId || !await TryWriteToTenantAsync(group.Key, group, ct))
                main.AddRange(group);
        }
        // Last, so that a main database that fails doesn't cost the tenants their entries.
        if (main.Count > 0)
            await OnMainAsync(context => InsertAsync(context, main, ct));
    }

    /// <summary>Writes a tenant's entries to its own database; false when they belong in the main one instead.</summary>
    private async Task<bool> TryWriteToTenantAsync(Guid tenantId, IEnumerable<CmsLogEntry> entries, CancellationToken ct)
    {
        if (_scopes == null || _sites == null || _outages.IsDown(tenantId))
            return false;
        try
        {
            if (!_sites.TenantIds.Contains(tenantId))
                return false;
            return await OnTenantAsync(tenantId, context => InsertAsync(context, entries, ct));
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Not logged: this is the log. The entries that say what is wrong with the database are kept in the main one.
            _outages.Report(tenantId);
            return false;
        }
    }

    private static async Task<bool> InsertAsync(LoggingDbContext context, IEnumerable<CmsLogEntry> entries, CancellationToken ct)
    {
        context.Set<LogEntryDTO>().AddRange(entries.Select(ToRow));
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();
        return true;
    }

    private Task<T> OnMainAsync<T>(Func<LoggingDbContext, Task<T>> run)
        => OwnDatabaseTenant == null ? run(_context) : OnTenantAsync(TenantDefaults.DefaultTenantId, run);

    private async Task<T> OnTenantAsync<T>(Guid tenantId, Func<LoggingDbContext, Task<T>> run)
    {
        using var tenant = TenantOverrideScope.Use(tenantId);
        using var site = new SiteScope().UseNoSite();
        await using var scope = _scopes!.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<LoggingDbContext>());
    }

    public async Task<LogEntryPage> ListAsync(LogEntryQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        query = query.Normalized();

        if (OwnDatabaseTenant is not { } tenantId)
        {
            var rows = Filter(_context, query);
            var total = await rows.CountAsync(ct);
            var page = await NewestFirst(rows).Skip(query.Skip).Take(query.Take).ToListAsync(ct);
            return new LogEntryPage(page.Select(ToStored).ToList(), total);
        }

        // Which rows are on the page is decided on their keys alone; only those rows are then read whole.
        var own = await KeysAsync(Filter(_context, query), isOwn: true, query, ct);
        return await OnMainAsync(async main =>
        {
            var shared = await KeysAsync(OfTenantOrHost(Filter(main, query), tenantId), isOwn: false, query, ct);
            var keys = own.Keys.Concat(shared.Keys)
                .OrderByDescending(k => k.TimestampUtc).ThenByDescending(k => k.IsOwn).ThenByDescending(k => k.Id)
                .Skip(query.Skip).Take(query.Take).ToList();
            var ownRows = await RowsAsync(_context, keys.Where(k => k.IsOwn), ct);
            var sharedRows = await RowsAsync(main, keys.Where(k => !k.IsOwn), ct);
            // A row that retention deleted meanwhile is left out.
            var items = keys
                .Select(k => (k.IsOwn ? ownRows : sharedRows).TryGetValue(k.Id, out var row) ? ToStored(row, k.IsOwn) : null)
                .OfType<StoredLogEntry>().ToList();
            return new LogEntryPage(items, own.Total + shared.Total);
        });
    }

    private readonly record struct RowKey(DateTime TimestampUtc, long Id, bool IsOwn);

    /// <summary>How many rows match, and the keys of those that can be on the page.</summary>
    private static async Task<(int Total, List<RowKey> Keys)> KeysAsync(
        IQueryable<LogEntryDTO> rows, bool isOwn, LogEntryQuery query, CancellationToken ct)
    {
        var total = await rows.CountAsync(ct);
        var keys = await NewestFirst(rows).Take((int)Math.Min(int.MaxValue, (long)query.Skip + query.Take))
            .Select(r => new { r.TimestampUtc, r.Id }).ToListAsync(ct);
        return (total, keys.Select(k => new RowKey(k.TimestampUtc, k.Id, isOwn)).ToList());
    }

    private static async Task<Dictionary<long, LogEntryDTO>> RowsAsync(LoggingDbContext context, IEnumerable<RowKey> keys, CancellationToken ct)
    {
        var ids = keys.Select(k => k.Id).ToList();
        return ids.Count == 0
            ? []
            : await context.Set<LogEntryDTO>().AsNoTracking().Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
    }

    private static IQueryable<LogEntryDTO> NewestFirst(IQueryable<LogEntryDTO> rows)
        => rows.OrderByDescending(r => r.TimestampUtc).ThenByDescending(r => r.Id);

    /// <summary>What the main database shows on a tenant's site: that tenant's entries and those of the host itself.</summary>
    private static IQueryable<LogEntryDTO> OfTenantOrHost(IQueryable<LogEntryDTO> rows, Guid tenantId)
        => rows.Where(r => r.TenantId == null || r.TenantId == tenantId);

    private static IQueryable<LogEntryDTO> Filter(LoggingDbContext context, LogEntryQuery query)
    {
        var rows = context.Set<LogEntryDTO>().AsNoTracking();
        if (query.MinimumLevel is { } level)
        {
            var value = (int)level;
            rows = rows.Where(r => r.LevelValue >= value);
        }
        if (query.From is { } from)
        {
            var fromUtc = from.UtcDateTime;
            rows = rows.Where(r => r.TimestampUtc >= fromUtc);
        }
        if (query.To is { } to)
        {
            var toUtc = to.UtcDateTime;
            rows = rows.Where(r => r.TimestampUtc <= toUtc);
        }
        if (query.Text is { } text)
        {
            var needle = text.ToLower();
            rows = rows.Where(r =>
                r.Message.ToLower().Contains(needle)
                || (r.Exception != null && r.Exception.ToLower().Contains(needle))
                || (r.Category != null && r.Category.ToLower().Contains(needle)));
        }
        if (query.Category is { } category)
        {
            var needle = category.ToLower();
            rows = rows.Where(r => r.Category != null && r.Category.ToLower().Contains(needle));
        }
        if (query.SiteId is { } siteId)
            rows = rows.Where(r => r.SiteId == siteId);
        if (query.TenantId is { } tenantId)
            rows = rows.Where(r => r.TenantId == tenantId);

        return rows;
    }

    public async Task<StoredLogEntry?> GetAsync(long id, CancellationToken ct = default)
    {
        if (OwnDatabaseTenant is not { } tenantId)
            return await FindAsync(_context.Set<LogEntryDTO>(), id, isOwn: false, ct);
        // long.MinValue has no positive counterpart, and is no row's id either.
        if (id < 0)
            return id == long.MinValue ? null : await FindAsync(_context.Set<LogEntryDTO>(), -id, isOwn: true, ct);
        return await OnMainAsync(main => FindAsync(OfTenantOrHost(main.Set<LogEntryDTO>(), tenantId), id, isOwn: false, ct));
    }

    private static async Task<StoredLogEntry?> FindAsync(IQueryable<LogEntryDTO> rows, long id, bool isOwn, CancellationToken ct)
    {
        var row = await rows.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        return row is null ? null : ToStored(row, isOwn);
    }

    public async Task<int> DeleteBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default)
    {
        var removed = 0;
        while (true)
        {
            var batch = await _context.Set<LogEntryDTO>()
                .Where(r => r.TimestampUtc < cutoffUtc)
                .OrderBy(r => r.TimestampUtc).ThenBy(r => r.Id)
                .Take(DeleteBatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
                return removed;
            _context.RemoveRange(batch);
            await _context.SaveChangesAsync(ct);
            _context.ChangeTracker.Clear();
            removed += batch.Count;
        }
    }

    internal static LogEntryDTO ToRow(CmsLogEntry entry) => new()
    {
        TimestampUtc = entry.Timestamp.UtcDateTime,
        Level = entry.Level.ToString(),
        LevelValue = (int)entry.Level,
        Message = entry.Message ?? string.Empty,
        MessageTemplate = entry.MessageTemplate,
        Exception = entry.Exception,
        Category = Truncate(entry.Category, LogEntryDTOEntityConfiguration.CategoryMaxLength),
        RequestPath = Truncate(entry.RequestPath, LogEntryDTOEntityConfiguration.RequestPathMaxLength),
        TraceId = Truncate(entry.TraceId, LogEntryDTOEntityConfiguration.TraceIdMaxLength),
        MachineName = Truncate(entry.MachineName, LogEntryDTOEntityConfiguration.MachineNameMaxLength),
        PropertiesJson = entry.Properties is { Count: > 0 } properties ? JsonSerializer.Serialize(properties) : null,
        TenantId = entry.TenantId,
        SiteId = entry.SiteId
    };

    internal static StoredLogEntry ToStored(LogEntryDTO row) => ToStored(row, isOwn: false);

    private static StoredLogEntry ToStored(LogEntryDTO row, bool isOwn) => new(
        isOwn ? -row.Id : row.Id,
        new CmsLogEntry(
            new DateTimeOffset(DateTime.SpecifyKind(row.TimestampUtc, DateTimeKind.Utc)),
            Enum.IsDefined(typeof(LogLevel), row.LevelValue) ? (LogLevel)row.LevelValue : LogLevel.None,
            row.Message,
            row.MessageTemplate,
            row.Exception,
            row.Category,
            row.RequestPath,
            row.TraceId,
            row.MachineName,
            ReadProperties(row.PropertiesJson))
        {
            TenantId = row.TenantId,
            SiteId = row.SiteId
        });

    private static IReadOnlyDictionary<string, string?> ReadProperties(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new Dictionary<string, string?>();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? new Dictionary<string, string?>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string?>();
        }
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
