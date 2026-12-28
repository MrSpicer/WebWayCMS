namespace WebWayCMS.PersonalData;

/// <summary>Which database a contributor's data lives in.</summary>
public enum PersonalDataStore
{
    /// <summary>The main database (the catalog): accounts, tokens and logs.</summary>
    Catalog,

    /// <summary>Each tenant's database: content, routes, media and editing awareness.</summary>
    Tenant,
}

/// <summary>
/// One package's part of a person's data: what it exports for and how it erases a user. Registered with
/// <c>IWebWayCmsBuilder.AddPersonalDataContributor&lt;T&gt;()</c>; the Accounts module's personal data service runs every
/// contributor in its <see cref="Store"/>. Contributors must be safe to run more than once: an erasure is retried
/// after a failure and after a database backup is restored.
/// </summary>
public interface IPersonalDataContributor
{
    /// <summary>The section name the exported data appears under, e.g. <c>Accounts</c> or <c>Content</c>.</summary>
    string SectionName { get; }

    /// <summary>Whether the data is in the catalog or in every tenant database.</summary>
    PersonalDataStore Store { get; }

    /// <summary>
    /// The user's own data from this contributor, as JSON-serializable data for <see cref="SectionName"/>. Null when
    /// there is nothing to export.
    /// </summary>
    Task<object?> ExportAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// The sites the user's data in the current tenant database belongs to; null in the list is data of the whole tenant (every
    /// one of its sites). Exporting or purging the user needs the permission on each. None for a catalog contributor.
    /// </summary>
    Task<IReadOnlyCollection<Guid?>> SitesAsync(string userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyCollection<Guid?>>([]);

    /// <summary>Erases the user's data.</summary>
    Task EraseAsync(string userId, CancellationToken ct = default);
}
