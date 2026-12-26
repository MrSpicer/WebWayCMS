namespace WebWayCMS.Data.Services.Retention;

/// <summary>
/// One kind of data deleted for good once it is older than the days the host sets in the <c>DataRetention</c> section under
/// <see cref="Key"/> (<see cref="DefaultDays"/> when it sets none; <c>0</c> keeps it forever). The admin host's
/// <c>DataRetentionService</c> runs every rule regularly, as the system, each run on its own DI scope: once per site (in its
/// <c>ISiteScope</c>) when <see cref="PerSite"/>, once per tenant when <see cref="PerTenant"/>, else once with no site. Register as a singleton (<c>TryAddEnumerable</c>).
/// </summary>
public interface IDataRetentionRule
{
    /// <summary>The rule's key in the <c>DataRetention</c> section, e.g. <c>RecycleBin</c>.</summary>
    string Key { get; }

    /// <summary>The days kept when the host sets none.</summary>
    int DefaultDays { get; }

    /// <summary>Whether the rule runs once per site, in its tenant's database; else once, with no site.</summary>
    bool PerSite { get; }

    /// <summary>
    /// Whether a rule that is not <see cref="PerSite"/> runs once in the main database and once in the database of each other
    /// tenant the host serves, with no site.
    /// </summary>
    bool PerTenant => false;

    /// <summary>
    /// Deletes what is older than <paramref name="cutoffUtc"/>, reading services from <paramref name="services"/> (the run's
    /// scope). Returns how many items went.
    /// </summary>
    Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default);
}
