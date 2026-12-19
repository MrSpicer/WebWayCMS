using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

namespace WebWayCMS.Startup;

/// <summary>Runs the boot steps registered for a position, each on its own scope, in registration order.</summary>
internal static class CmsBootSteps
{
    /// <summary>
    /// Runs every step at <paramref name="position"/>. A failure is logged with the step's name; it stops the boot
    /// when <paramref name="throwOnError"/>, else the next step runs.
    /// </summary>
    internal static WebApplication RunBootSteps(this WebApplication app, CmsBootPosition position, bool throwOnError)
    {
        foreach (var step in app.Services.GetServices<CmsBootStep>().Where(s => s.Position == position))
        {
            using var scope = app.Services.CreateScope();
            try
            {
                step.RunAsync(scope.ServiceProvider, app.Lifetime.ApplicationStopping).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log.ForContext(typeof(CmsBootSteps)).Error(ex, "The startup step '{Step}' failed.", step.Name);
                if (throwOnError)
                    throw;
            }
        }

        return app;
    }

    internal static IServiceCollection AddCmsBootStep(
        this IServiceCollection services, CmsBootPosition position, string name, Func<IServiceProvider, CancellationToken, Task> run)
        => services.AddSingleton(new CmsBootStep(position, name, run));

    internal static IServiceCollection AddCmsPipelineStep(
        this IServiceCollection services, CmsPipelinePosition position, Action<WebApplication> configure)
        => services.AddSingleton(new CmsPipelineStep(position, configure));
}
