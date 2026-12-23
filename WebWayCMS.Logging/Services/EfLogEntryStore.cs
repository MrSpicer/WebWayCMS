using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.EntityConfiguration;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// Keeps log entries in the CMS database's <c>LogEntries</c> table through EF Core. Only portable LINQ is used
/// (no provider-specific functions or column types), so it works on whichever provider the context runs on.
/// Bounded columns are truncated rather than failing the batch.
/// </summary>
public sealed class EfLogEntryStore : ILogEntryStore
{
    internal const int DeleteBatchSize = 1000;

    private readonly LoggingDbContext _context;

    public EfLogEntryStore(LoggingDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task WriteAsync(IReadOnlyList<CmsLogEntry> entries, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
            return;

        _context.Set<LogEntryDTO>().AddRange(entries.Select(ToRow));
        await _context.SaveChangesAsync(ct);
        _context.ChangeTracker.Clear();
    }

    public async Task<LogEntryPage> ListAsync(LogEntryQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        query = query.Normalized();

        var rows = _context.Set<LogEntryDTO>().AsNoTracking();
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

        var total = await rows.CountAsync(ct);
        var page = await rows
            .OrderByDescending(r => r.TimestampUtc)
            .ThenByDescending(r => r.Id)
            .Skip(query.Skip)
            .Take(query.Take)
            .ToListAsync(ct);

        return new LogEntryPage(page.Select(ToStored).ToList(), total);
    }

    public async Task<StoredLogEntry?> GetAsync(long id, CancellationToken ct = default)
    {
        var row = await _context.Set<LogEntryDTO>().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        return row is null ? null : ToStored(row);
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

    internal static StoredLogEntry ToStored(LogEntryDTO row) => new(
        row.Id,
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
