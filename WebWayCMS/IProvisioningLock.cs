namespace WebWayCMS;

/// <summary>
/// Lets one host at a time prepare a database: migrations, the default site, registrations, boot steps and the content
/// seed. Hosts that start together take turns, so the later ones find the work done.
/// </summary>
public interface IProvisioningLock
{
    /// <summary>Waits for the lock. Disposing the result releases it, and so does the process dying.</summary>
    Task<IAsyncDisposable> AcquireAsync(CancellationToken ct = default);
}
