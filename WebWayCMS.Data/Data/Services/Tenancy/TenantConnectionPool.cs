using Npgsql;

namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Caps the connections to one tenant's database: pools multiply by tenants and hosts.</summary>
public static class TenantConnectionPool
{
    /// <summary>
    /// <paramref name="connectionString"/> with at most <paramref name="maxPoolSize"/> pooled connections; unchanged when
    /// it sets a maximum itself. Every connection to a tenant must come through here: another string is another pool.
    /// </summary>
    public static string Limit(string connectionString, int maxPoolSize)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (builder.ShouldSerialize("Maximum Pool Size"))
            return connectionString;
        builder.MaxPoolSize = Math.Max(maxPoolSize, builder.MinPoolSize);
        return builder.ConnectionString;
    }
}
