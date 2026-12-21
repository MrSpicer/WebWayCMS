namespace WebWayCMS.Data.Services.Caching;

/// <summary>
/// The catalog's own stamp (tenants, sites, host names, languages, settings): a second row beside the default tenant's
/// content stamp in the main database. A host without the catalog registers none.
/// </summary>
public interface ICatalogGenerationStore : ICacheGenerationStore;
