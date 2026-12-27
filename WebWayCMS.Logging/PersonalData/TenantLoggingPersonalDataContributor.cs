using WebWayCMS.Data.DbContexts;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Logging.PersonalData;

/// <summary>
/// The log rows in a tenant's own database, where every host writes that tenant's entries: deletes those that carry the user's
/// email, as <see cref="LoggingPersonalDataContributor"/> does in the catalog. Nothing is exported.
/// </summary>
public sealed class TenantLoggingPersonalDataContributor : IPersonalDataContributor
{
    private readonly LoggingDbContext _context;
    private readonly IUserEmailLookup? _emails;

    public TenantLoggingPersonalDataContributor(LoggingDbContext context, IUserEmailLookup? emails = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _emails = emails;
    }

    public string SectionName => "Logging";

    public PersonalDataStore Store => PersonalDataStore.Tenant;

    public Task<object?> ExportAsync(string userId, CancellationToken ct = default) => Task.FromResult<object?>(null);

    public Task EraseAsync(string userId, CancellationToken ct = default)
        => LogEntryScrub.RunAsync(_context, _emails, userId, ct);
}
