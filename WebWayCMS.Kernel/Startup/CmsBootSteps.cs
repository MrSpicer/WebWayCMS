using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Serilog;

namespace WebWayCMS.Startup;

/// <summary>Runs the boot steps registered for a position, each on its own scope, in registration order.</summary>
internal static class CmsBootSteps
{
    /// <summary>
    /// Runs every step at <paramref name="position"/>, once per site or once with no site as it was registered. A failure is logged with the step's name; it stops the boot
    /// when <paramref name="throwOnError"/>, else the next step runs.
    /// </summary>
    internal static IHost RunBootSteps(this IHost app, CmsBootPosition position, bool throwOnError)
    {
        foreach (var step in app.Services.GetServices<CmsBootStep>().Where(s => s.Position == position))
        {
            void Failed(Exception ex)
                => Log.ForContext(typeof(CmsBootSteps)).Error(ex, "The startup step '{Step}' failed.", step.Name);
            void Run(IServiceProvider services)
                => step.RunAsync(services, app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping).GetAwaiter().GetResult();

            if (step.Scope == CmsBootStepScope.NoSite)
                app.RunWithNoSite(throwOnError, Failed, Run);
            else
                app.ForEachSite(throwOnError, Failed, Run);
        }

        return app;
    }

    internal static IServiceCollection AddCmsBootStep(
        this IServiceCollection services, CmsBootPosition position, string name, Func<IServiceProvider, CancellationToken, Task> run,
        CmsBootStepScope scope = CmsBootStepScope.EachSite)
        => services.AddSingleton(new CmsBootStep(position, name, run, scope));

    internal static IServiceCollection AddCmsPipelineStep(
        this IServiceCollection services, CmsPipelinePosition position, Action<WebApplication> configure)
        => services.AddSingleton(new CmsPipelineStep(position, configure));
}
