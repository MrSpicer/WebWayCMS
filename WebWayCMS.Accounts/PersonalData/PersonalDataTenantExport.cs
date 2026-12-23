namespace WebWayCMS.Accounts.PersonalData;

/// <summary>One tenant database's part of a personal data export.</summary>
/// <param name="TenantId">The tenant whose database was read.</param>
/// <param name="Sections">Each tenant contributor's section, by section name.</param>
/// <param name="Error">Why this tenant's data could not be read, or null when it was.</param>
public sealed record PersonalDataTenantExport(
    Guid TenantId,
    IReadOnlyDictionary<string, object?> Sections,
    string? Error = null);
