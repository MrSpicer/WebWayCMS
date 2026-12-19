namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Forces the tenant of work that must target one tenant explicitly (provisioning its database).</summary>
public static class TenantOverrideScope
{
    private static readonly AsyncLocal<Guid?> Current = new();

    public static Guid? TenantId => Current.Value;

    public static IDisposable Use(Guid tenantId)
    {
        var previous = Current.Value;
        Current.Value = tenantId;
        return new Lease(previous);
    }

    private sealed class Lease(Guid? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
