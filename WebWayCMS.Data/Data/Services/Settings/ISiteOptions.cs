namespace WebWayCMS.Data.Services.Settings;

/// <summary>Binds an options type for the current site from the layered configuration (host, tenant, site).</summary>
public interface ISiteOptions<TOptions> where TOptions : class
{
    TOptions Value { get; }
}
