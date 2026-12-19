namespace WebWayCMS.Data.Models;

/// <summary>A tenant: the storage boundary owning one or more sites and their own database. The default tenant has no
/// connection string and uses the catalog's main database.</summary>
public record TenantDTO
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>True for the one tenant whose database is the catalog (at most one, filtered unique index).</summary>
    public bool IsDefault { get; set; }

    /// <summary>The protected connection string; null for the default tenant.</summary>
    public string? ConnectionString { get; set; }

    public TenantState State { get; set; } = TenantState.Active;

    public DateTime CreatedUtc { get; set; }
}
