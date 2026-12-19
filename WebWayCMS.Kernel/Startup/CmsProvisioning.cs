using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

namespace WebWayCMS.Startup;

/// <summary>Takes the <see cref="IProvisioningLock"/> for the boot, waiting for a database that is still starting.</summary>
[ExcludeFromCodeCoverage]
internal static class CmsProvisioning
{
    private const int MaxAttempts = 10;

    /// <summary>
    /// Runs <paramref name="provision"/> while holding the lock. With no lock registered (the configuration-less
    /// registration) it just runs. When the lock can't be taken the boot stops, or with <paramref name="throwOnError"/>
    /// off goes on without it, as every step then logs its own failure.
    /// </summary>
    internal static void RunProvisioning(this WebApplication app, bool throwOnError, Action provision)
    {
        // A host told to leave the schema and the site alone has no database to prepare (tests), so none to lock.
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_MIGRATIONS") && CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_DEFAULTSITE"))
        {
            provision();
            return;
        }

        using var scope = app.Services.CreateScope();
        var held = scope.ServiceProvider.GetService<IProvisioningLock>() is { } provisioningLock
            ? Acquire(provisioningLock, throwOnError, app.Lifetime.ApplicationStopping)
            : null;
        try
        {
            provision();
        }
        finally
        {
            held?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static IAsyncDisposable? Acquire(IProvisioningLock provisioningLock, bool throwOnError, CancellationToken ct)
    {
        var logger = Log.ForContext(typeof(CmsProvisioning));
        var delay = TimeSpan.FromSeconds(3);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return provisioningLock.AcquireAsync(ct).GetAwaiter().GetResult();
            }
            catch (Exception ex) when (CmsMigrationRunner.IsTransientDbStartupException(ex) && attempt < MaxAttempts)
            {
                logger.Warning("Database not yet available (attempt {Attempt}/{Max}). Retrying in {Delay}s...",
                    attempt, MaxAttempts, delay.TotalSeconds);
                Thread.Sleep(delay);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
            }
            catch (Exception ex)
            {
                logger.Error(ex, "The database could not be locked for provisioning.");
                if (throwOnError)
                    throw;
                return null;
            }
        }
    }
}
