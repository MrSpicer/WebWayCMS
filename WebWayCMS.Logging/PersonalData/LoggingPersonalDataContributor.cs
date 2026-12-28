using WebWayCMS.Data.DbContexts;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Logging.PersonalData;

/// <summary>
/// The Logging module's personal data contributor: deletes the log rows that still carry the user's email (rows written
/// before user ids replaced emails in logs). Runs in the catalog before the Identity user is removed, while the address
/// is still known (<see cref="TenantLoggingPersonalDataContributor"/> does the tenants' databases). Nothing is exported: log entries are operator data and can name other people.
/// </summary>
public sealed class LoggingPersonalDataContributor : IPersonalDataContributor
{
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

    public Task EraseAsync(string userId, CancellationToken ct = default)
        => LogEntryScrub.RunAsync(_context, _emails, userId, ct);
}
