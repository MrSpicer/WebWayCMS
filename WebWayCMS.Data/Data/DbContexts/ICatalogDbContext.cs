namespace WebWayCMS.Data.DbContexts;

/// <summary>Marks a DbContext whose tables live in the catalog (the main database), never in a tenant database.</summary>
public interface ICatalogDbContext;
