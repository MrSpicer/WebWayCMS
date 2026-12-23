namespace WebWayCMS.Accounts.PersonalData;

/// <summary>A user's complete personal data export: the catalog sections and one entry per tenant database read.</summary>
public sealed record PersonalDataExport(
    string UserId,
    DateTime ExportedUtc,
    IReadOnlyDictionary<string, object?> Catalog,
    IReadOnlyList<PersonalDataTenantExport> Tenants);
