using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Logging.PersonalData;

/// <summary>
/// The Logging module's personal data contributor: deletes the log rows that still carry the user's email (rows written
/// before user ids replaced emails in logs). Runs in the catalog before the Identity user is removed, while the address
/// is still known. Nothing is exported: log entries are operator data and can name other people.
/// </summary>
public sealed class LoggingPersonalDataContributor : IPersonalDataContributor
{
    internal const int BatchSize = 500;

    private readonly LoggingDbContext _context;
    private readonly IUserEmailLookup? _emails;

    public LoggingPersonalDataContributor(LoggingDbContext context, IUserEmailLookup? emails = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _emails = emails;
    }

    public string SectionName => "Logging";

    public PersonalDataStore Store => PersonalDataStore.Catalog;

    public Task<object?> ExportAsync(string userId, CancellationToken ct = default)
        => Task.FromResult<object?>(Array.Empty<string>());

    public async Task EraseAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || _emails == null)
            return;
        var email = await _emails.FindEmailAsync(userId, ct);
        if (string.IsNullOrWhiteSpace(email))
            return;

        var needle = email.Trim().ToLowerInvariant();
        while (true)
        {
            var batch = await _context.Set<LogEntryDTO>()
                .Where(r => r.Message.ToLower().Contains(needle)
                    || (r.MessageTemplate != null && r.MessageTemplate.ToLower().Contains(needle))
                    || (r.Exception != null && r.Exception.ToLower().Contains(needle))
                    || (r.RequestPath != null && r.RequestPath.ToLower().Contains(needle))
                    || (r.PropertiesJson != null && r.PropertiesJson.ToLower().Contains(needle)))
                .OrderBy(r => r.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
                return;
            _context.RemoveRange(batch);
            await _context.SaveChangesAsync(ct);
            _context.ChangeTracker.Clear();
        }
    }
}
